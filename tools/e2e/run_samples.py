"""Publish the local demos and keep their loopback servers in one VS Code task."""
from contextlib import ExitStack
import errno
from http.client import HTTPConnection, HTTPException
import os
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import NamedTemporaryFile
from threading import Event, Thread

from serve_static import create_server

apps = {"Showcase": 8765, "Examples": 8766, "TraceViewer": 8767, "DnetImageLab": 8768, "DnetDocLab": 8769}
packages = ("Dnet.NetWasm", "Dnet.NetWasm.Themes", "Dnet.Image", "Dnet.NetWasm.ImageEditor")


def publish(name, project):
    if name == "Examples":
        # Examples consumes local packages. Their preview version stays the same across edits.
        for package in packages:
            subprocess.run(["dotnet", "pack", f"src/{package}", "-c", "Release", "-o", "artifacts/packages"], check=True)
            cached = project / "obj/packages" / package.lower()
            if cached.is_dir():
                shutil.rmtree(cached)
    args = ["dotnet", "publish", project, "-c", "Release", "-nologo"]
    if name == "Examples":
        args.extend(["--force", "--disable-build-servers"])
    subprocess.run(args, check=True)


def already_serving(root, port):
    # A previous standalone server may still be running. Verify its exact directory,
    # even when another checkout has the same index.html.
    if not root.is_dir():
        return False
    connection = HTTPConnection("127.0.0.1", port, timeout=2)
    try:
        with NamedTemporaryFile(dir=root, suffix=".txt") as probe:
            token = os.urandom(16)
            probe.write(token)
            probe.flush()
            connection.request("GET", "/" + Path(probe.name).name)
            response = connection.getresponse()
            return response.status == 200 and response.read(len(token) + 1) == token
    except (OSError, HTTPException):
        return False
    finally:
        connection.close()


def main():
    os.chdir(Path(__file__).resolve().parents[2])
    os.environ["SERVE_QUIET"] = "1"
    print("Publishing samples", flush=True)
    with ExitStack() as stack:
        servers = {}
        for name, port in apps.items():
            project = Path("samples") / (name if name in ("DnetImageLab", "DnetDocLab") else f"Dnet.NetWasm.{name}")
            publish(name, project)
            root = project / "bin/Release/net10.0-netwasm/publish"
            try:
                servers[name] = stack.enter_context(create_server(root, port))
            except OSError as error:
                if error.errno != errno.EADDRINUSE or not already_serving(root, port):
                    sys.exit(f"{name} (127.0.0.1:{port}): {error}")
        for server in servers.values():
            Thread(target=server.serve_forever, daemon=True).start()
        for name, port in apps.items():
            print(f"{name}: http://127.0.0.1:{port}/" + ("" if name in servers else " (already running)"))
        # VS Code launches Chrome when this line appears.
        print("Samples ready", flush=True)
        Event().wait()


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as error:
        sys.exit(error.returncode)
    except KeyboardInterrupt:
        pass
