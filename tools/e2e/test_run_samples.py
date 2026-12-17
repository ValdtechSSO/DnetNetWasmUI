"""Exercise the F5 launcher with real loopback servers and no AOT builds."""
from contextlib import ExitStack
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread
import unittest
from unittest.mock import Mock, patch

import run_samples


class SampleLauncherTests(unittest.TestCase):
    def test_pdf_lab_launch_publishes_only_the_pdf_lab(self):
        with (patch.object(run_samples, "publish") as publish,
              patch.object(run_samples, "serve_samples") as serve,
              patch.object(run_samples.os, "chdir"), patch.dict(run_samples.os.environ)):
            run_samples.main("DnetPdfLab")
        project = Path("samples/DnetPdfLab")
        publish.assert_called_once_with("DnetPdfLab", project)
        self.assertEqual(serve.call_args.args[0], {"DnetPdfLab": (project / "bin/Release/net10.0-netwasm/publish", 8770)})

    def test_f5_includes_document_lab(self):
        with (patch.object(run_samples, "publish") as publish,
              patch.object(run_samples, "serve_samples") as serve,
              patch.object(run_samples.os, "chdir"), patch.dict(run_samples.os.environ)):
            run_samples.main()
        project = Path("samples/DnetDocLab")
        publish.assert_any_call("DnetDocLab", project)
        published = serve.call_args.args[0]
        self.assertEqual(published["DnetDocLab"], (project / "bin/Release/net10.0-netwasm/publish", 8769))
        pdf = Path("samples/DnetPdfLab")
        publish.assert_any_call("DnetPdfLab", pdf)
        self.assertEqual(published["DnetPdfLab"], (pdf / "bin/Release/net10.0-netwasm/publish", 8770))
        self.assertEqual(set(published), {"Showcase", "Examples", "TraceViewer", "DnetImageLab", "DnetDocLab", "DnetPdfLab"})


class SharedServerTests(unittest.TestCase):
    def setUp(self):
        self.stack = ExitStack()
        self.addCleanup(self.stack.close)
        self.stack.enter_context(patch.dict(run_samples.os.environ, SERVE_QUIET="1"))
        self.root = Path(self.stack.enter_context(TemporaryDirectory()))
        self.server = self.stack.enter_context(run_samples.create_server(self.root, 0))
        self.port = self.server.server_port
        Thread(target=self.server.serve_forever, daemon=True).start()
        self.stack.callback(self.server.shutdown)

    def test_releases_only_ports_acquired_by_the_task(self):
        stop = Mock()
        stop.wait.return_value = True
        run_samples.serve_samples({"DnetDocLab": (self.root, self.port)}, stop)
        self.assertTrue(run_samples.already_serving(self.root, self.port))

    def test_recovers_reused_port_after_standalone_server_exits(self):
        def release_then_check(timeout=None):
            if self.server.fileno() != -1:
                self.assertIsNotNone(timeout)
                self.server.shutdown()
                self.server.server_close()
                return False
            self.assertIsNone(timeout)
            self.assertTrue(run_samples.already_serving(self.root, self.port))
            return True

        stop = Mock()
        stop.wait.side_effect = release_then_check
        run_samples.serve_samples({"DnetDocLab": (self.root, self.port)}, stop)
        self.assertFalse(run_samples.already_serving(self.root, self.port))

    def test_rejects_another_directory_on_the_same_port(self):
        with TemporaryDirectory() as other, self.assertRaisesRegex(SystemExit, "port .* in use"):
            run_samples.serve_samples({"DnetDocLab": (Path(other), self.port)}, Mock())
        self.assertTrue(run_samples.already_serving(self.root, self.port))


if __name__ == "__main__":
    unittest.main()
