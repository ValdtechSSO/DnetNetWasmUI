// The /AirTraffic radar. C# simulates; this module only draws and reports input:
// - a WebGL canvas with one point per flight (additive blending, so busy corridors glow), uploaded from views onto the
//   simulation's own buffers (copyTo: one native copy per frame, nothing per flight);
// - a 2D overlay for the graticule, the airports, the storm and the tracked flight;
// - the camera (wheel zoom, drag pan, smooth tracking), the draggable storm and picking, reported to C# as "pick|x|y" and
//   "storm|x|y" in map coordinates (x, y in [0, 1], equirectangular).
// No HTML is parsed here, so the strict Content Security Policy (Trusted Types) stays satisfied.

const VERTEX = `
attribute vec2 a_pos;
attribute float a_status;
uniform vec2 u_center;
uniform vec2 u_scale;
uniform float u_size;
varying float v_status;
void main() {
  vec2 p = (a_pos - u_center) * u_scale;
  gl_Position = vec4(p.x, -p.y, 0.0, 1.0);
  gl_PointSize = a_status > 1.5 ? u_size * 1.6 : u_size;
  v_status = a_status;
}`;

const FRAGMENT = `
precision mediump float;
varying float v_status;
uniform float u_pulse;
void main() {
  vec2 d = gl_PointCoord - vec2(0.5);
  float r = dot(d, d);
  if (r > 0.25) discard;
  float a = smoothstep(0.25, 0.0, r);
  vec3 c = v_status < 0.5 ? vec3(0.20, 0.85, 1.0)
         : v_status < 1.5 ? vec3(1.0, 0.72, 0.16)
         : v_status < 2.5 ? vec3(1.0, 0.25, 0.25)
         : vec3(0.95, 0.30, 0.95);
  float alpha = v_status > 1.5 ? 0.8 + 0.2 * u_pulse : 0.62;
  gl_FragColor = vec4(c * a * alpha, a * alpha);
}`;

let radar = null;

function compile(gl, type, source) {
  const shader = gl.createShader(type);
  gl.shaderSource(shader, source);
  gl.compileShader(shader);
  if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader) || "shader");
  return shader;
}

function createRadar(host, airports, report) {
  const glCanvas = document.createElement("canvas");
  const overlay = document.createElement("canvas");
  glCanvas.className = "atc-gl";
  overlay.className = "atc-overlay";
  host.append(glCanvas, overlay);
  const gl = glCanvas.getContext("webgl", { antialias: false, alpha: true, premultipliedAlpha: true, preserveDrawingBuffer: false });
  const ctx = overlay.getContext("2d");
  if (!gl || !ctx) throw new Error("WebGL is not available");

  const program = gl.createProgram();
  gl.attachShader(program, compile(gl, gl.VERTEX_SHADER, VERTEX));
  gl.attachShader(program, compile(gl, gl.FRAGMENT_SHADER, FRAGMENT));
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program) || "program");
  const loc = {
    pos: gl.getAttribLocation(program, "a_pos"),
    status: gl.getAttribLocation(program, "a_status"),
    center: gl.getUniformLocation(program, "u_center"),
    scale: gl.getUniformLocation(program, "u_scale"),
    size: gl.getUniformLocation(program, "u_size"),
    pulse: gl.getUniformLocation(program, "u_pulse"),
  };
  const posBuffer = gl.createBuffer();
  const statusBuffer = gl.createBuffer();

  const state = {
    host, glCanvas, overlay, gl, ctx, program, loc, posBuffer, statusBuffer, report,
    airports: airports.split(";").filter(Boolean).map(entry => {
      const [code, x, y, weight] = entry.split("|");
      return { code, x: Number(x), y: Number(y), weight: Number(weight) };
    }),
    positions: new Float32Array(0),
    status: new Uint8Array(0),
    capacity: 0,
    count: 0,
    width: 1, height: 1, dpr: 1,
    cx: 0.5, cy: 0.5, zoom: 1,
    targetZoom: 1,
    tracked: -1, trackedLabel: "",
    storm: { on: false, x: 0, y: 0, r: 0 },
    drag: null,
    stormPending: null, stormRaf: 0,
    disposed: false,
  };

  const resize = () => {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const w = Math.max(1, Math.floor(host.clientWidth));
    const h = Math.max(1, Math.floor(host.clientHeight));
    state.width = w; state.height = h; state.dpr = dpr;
    for (const c of [glCanvas, overlay]) {
      c.width = Math.floor(w * dpr);
      c.height = Math.floor(h * dpr);
    }
  };
  resize();
  resetCamera(state);
  state.resizeObserver = typeof ResizeObserver === "function" ? new ResizeObserver(resize) : null;
  state.resizeObserver?.observe(host);

  // The map is 2:1; at zoom 1 it fits the canvas. Screen <-> map.
  state.worldPx = () => Math.min(state.width, state.height * 2) * state.zoom;
  state.toScreen = (x, y) => {
    const wp = state.worldPx();
    return [state.width / 2 + (x - state.cx) * wp, state.height / 2 + (y - state.cy) * wp / 2];
  };
  state.toMap = (sx, sy) => {
    const wp = state.worldPx();
    return [state.cx + (sx - state.width / 2) / wp, state.cy + (sy - state.height / 2) / (wp / 2)];
  };

  const local = e => {
    const r = overlay.getBoundingClientRect();
    return [e.clientX - r.left, e.clientY - r.top];
  };

  const insideStorm = (sx, sy) => {
    const s = state.storm;
    if (!s.on) return false;
    const [mx, my] = state.toMap(sx, sy);
    const lat = 90 - s.y * 180;
    const dx = (mx - s.x) * 360 * Math.cos(lat * Math.PI / 180);
    const dy = (my - s.y) * 180;
    return dx * dx + dy * dy <= s.r * s.r;
  };

  const sendStorm = () => {
    state.stormRaf = 0;
    if (state.stormPending) report(`storm|${state.stormPending[0]}|${state.stormPending[1]}`);
    state.stormPending = null;
  };

  const onDown = e => {
    if (e.button !== 0) return;
    const [sx, sy] = local(e);
    overlay.setPointerCapture?.(e.pointerId);
    state.drag = { mode: insideStorm(sx, sy) ? "storm" : "pan", sx, sy, cx: state.cx, cy: state.cy, moved: false, sx0: state.storm.x, sy0: state.storm.y };
    if (state.drag.mode === "storm") overlay.dataset.dragging = "storm";
  };

  const onMove = e => {
    const [sx, sy] = local(e);
    if (!state.drag) {
      overlay.style.cursor = insideStorm(sx, sy) ? "grab" : "crosshair";
      return;
    }
    const d = state.drag;
    const dx = sx - d.sx;
    const dy = sy - d.sy;
    if (Math.abs(dx) + Math.abs(dy) > 4) d.moved = true;
    if (!d.moved) return;
    const wp = state.worldPx();
    if (d.mode === "storm") {
      state.storm.x = Math.min(1, Math.max(0, d.sx0 + dx / wp));
      state.storm.y = Math.min(0.95, Math.max(0.05, d.sy0 + dy / (wp / 2)));
      state.stormPending = [state.storm.x, state.storm.y];
      if (!state.stormRaf) state.stormRaf = requestAnimationFrame(sendStorm);
    } else {
      state.tracked = -1;
      state.cx = d.cx - dx / wp;
      state.cy = d.cy - dy / (wp / 2);
      clampCamera(state);
    }
  };

  const onUp = e => {
    const d = state.drag;
    state.drag = null;
    delete overlay.dataset.dragging;
    if (!d || d.moved) return;
    const [sx, sy] = local(e);
    const [mx, my] = state.toMap(sx, sy);
    // The pick radius follows the zoom: about 12 px on screen.
    const radiusDeg = 12 / state.worldPx() * 360;
    report(`pick|${mx}|${my}|${radiusDeg}`);
  };

  const onWheel = e => {
    e.preventDefault();
    const [sx, sy] = local(e);
    const [mx, my] = state.toMap(sx, sy);
    const minZoom = Math.max(1, state.width / Math.max(1, state.height * 2));
    const zoom = Math.min(60, Math.max(minZoom, state.zoom * Math.exp(-e.deltaY * 0.0015)));
    state.zoom = zoom;
    state.targetZoom = zoom;
    const [nx, ny] = state.toMap(sx, sy);
    state.cx += mx - nx;
    state.cy += my - ny;
    clampCamera(state);
  };

  overlay.addEventListener("pointerdown", onDown);
  overlay.addEventListener("pointermove", onMove);
  overlay.addEventListener("pointerup", onUp);
  overlay.addEventListener("pointercancel", () => { state.drag = null; });
  overlay.addEventListener("wheel", onWheel, { passive: false });
  overlay.addEventListener("dblclick", () => resetCamera(state));

  state.dispose = () => {
    state.disposed = true;
    state.resizeObserver?.disconnect();
    overlay.removeEventListener("pointerdown", onDown);
    overlay.removeEventListener("pointermove", onMove);
    overlay.removeEventListener("pointerup", onUp);
    overlay.removeEventListener("wheel", onWheel);
    if (state.stormRaf) cancelAnimationFrame(state.stormRaf);
    gl.deleteBuffer(posBuffer);
    gl.deleteBuffer(statusBuffer);
    gl.deleteProgram(program);
    glCanvas.remove();
    overlay.remove();
  };
  return state;
}

// The world view fills the radar's width and centres on the latitudes that carry traffic (about 60°S to 75°N).
// Keeps the map covering the radar: the centre cannot move closer to an edge than half the visible span.
function clampCamera(state) {
  const wp = state.worldPx();
  const halfW = state.width / 2 / wp;
  const halfH = state.height / 2 / (wp / 2);
  state.cx = halfW >= 0.5 ? 0.5 : Math.min(1 - halfW, Math.max(halfW, state.cx));
  state.cy = halfH >= 0.5 ? 0.5 : Math.min(1 - halfH, Math.max(halfH, state.cy));
}

function resetCamera(state) {
  state.tracked = -1;
  state.trackedLabel = "";
  state.zoom = Math.max(1, state.width / Math.max(1, state.height * 2));
  state.targetZoom = state.zoom;
  state.cx = 0.5;
  const halfView = 0.5 / state.zoom;            // half the visible map height, in map units
  state.cy = Math.min(1 - halfView, Math.max(halfView, (90 - 22) / 180));
}

export function startRadar(hostId, airports, report) {
  if (typeof document === "undefined") return { dispose() {} };
  const host = document.getElementById(hostId);
  if (!host) return { dispose() {} };
  try {
    radar = createRadar(host, airports, report);
  } catch (error) {
    report(`error|${error.message}`);
    return { dispose() {} };
  }
  const mine = radar;
  return { dispose() { mine.dispose(); if (radar === mine) radar = null; } };
}

export function trackFlight(index, label) {
  if (!radar) return;
  radar.tracked = index;
  radar.trackedLabel = label;
  radar.targetZoom = Math.max(radar.zoom, 7);
}

export function resetView() {
  if (radar) resetCamera(radar);
}

// Scrolls BlgGrid so that view row `viewIndex` is near the top: the grid maps its scroll range linearly onto its rows.
export function scrollGridToRow(hostId, viewIndex, rowCount, rowHeight) {
  if (typeof document === "undefined") return;
  const vp = document.querySelector(`#${hostId} .blg-viewport`);
  if (!vp || rowCount <= 0) return;
  const visible = Math.max(1, Math.floor(vp.clientHeight / Math.max(1, rowHeight)));
  const max = Math.max(0, vp.scrollHeight - vp.clientHeight);
  const ratio = Math.max(0, Math.min(1, (viewIndex - 2) / Math.max(1, rowCount - visible)));
  vp.scrollTop = Math.round(max * ratio);
}

// NetWasm hands a memory view either as a managed view object (copyTo) or as a typed array over linear memory, valid for the
// call: both end in one native copy into the radar's own buffer.
function copyInto(view, target) {
  if (ArrayBuffer.isView(view)) target.set(view);
  else if (typeof view?.copyTo === "function") view.copyTo(target, 0);
  else if (typeof view?.slice === "function") target.set(view.slice());
}

export function drawRadar(positionsView, statusView, count, stormOn, stormX, stormY, stormRadiusDeg) {
  const s = radar;
  if (!s || s.disposed) return;
  const { gl, loc } = s;

  // Grow the JS-side buffers when the simulation does; then one native copy each.
  if (s.capacity < count) {
    s.capacity = Math.max(count, Math.ceil(s.capacity * 1.5));
    s.positions = new Float32Array(s.capacity * 2);
    s.status = new Uint8Array(s.capacity);
    gl.bindBuffer(gl.ARRAY_BUFFER, s.posBuffer);
    gl.bufferData(gl.ARRAY_BUFFER, s.positions.byteLength, gl.DYNAMIC_DRAW);
    gl.bindBuffer(gl.ARRAY_BUFFER, s.statusBuffer);
    gl.bufferData(gl.ARRAY_BUFFER, s.status.byteLength, gl.DYNAMIC_DRAW);
  }
  copyInto(positionsView, s.positions);
  copyInto(statusView, s.status);
  s.count = count;
  if (!s.drag || s.drag.mode !== "storm") {
    s.storm.x = stormX;
    s.storm.y = stormY;
  }
  s.storm.on = stormOn;
  s.storm.r = stormRadiusDeg;

  // Camera: follow the tracked flight smoothly.
  if (s.tracked >= 0 && s.tracked < count) {
    const tx = s.positions[s.tracked * 2];
    const ty = s.positions[s.tracked * 2 + 1];
    if (Math.abs(tx - s.cx) > 0.5) s.cx = tx; // crossed the antimeridian
    s.cx += (tx - s.cx) * 0.18;
    s.cy += (ty - s.cy) * 0.18;
    s.zoom += (s.targetZoom - s.zoom) * 0.12;
    clampCamera(s);
  }

  const w = s.glCanvas.width;
  const h = s.glCanvas.height;
  gl.viewport(0, 0, w, h);
  gl.clearColor(0, 0, 0, 0);
  gl.clear(gl.COLOR_BUFFER_BIT);
  gl.enable(gl.BLEND);
  gl.blendFunc(gl.ONE, gl.ONE);
  gl.useProgram(s.program);
  const wp = s.worldPx();
  gl.uniform2f(loc.center, s.cx, s.cy);
  gl.uniform2f(loc.scale, 2 * wp / s.width, wp / s.height);
  gl.uniform1f(loc.size, Math.min(10, (2.3 + Math.log2(s.zoom) * 1.2)) * s.dpr);
  gl.uniform1f(loc.pulse, 0.5 + 0.5 * Math.sin(performance.now() / 160));
  gl.bindBuffer(gl.ARRAY_BUFFER, s.posBuffer);
  gl.bufferSubData(gl.ARRAY_BUFFER, 0, s.positions.subarray(0, count * 2));
  gl.enableVertexAttribArray(loc.pos);
  gl.vertexAttribPointer(loc.pos, 2, gl.FLOAT, false, 0, 0);
  gl.bindBuffer(gl.ARRAY_BUFFER, s.statusBuffer);
  gl.bufferSubData(gl.ARRAY_BUFFER, 0, s.status.subarray(0, count));
  gl.enableVertexAttribArray(loc.status);
  gl.vertexAttribPointer(loc.status, 1, gl.UNSIGNED_BYTE, false, 0, 0);
  gl.drawArrays(gl.POINTS, 0, count);

  drawOverlay(s);
}

function drawOverlay(s) {
  const { ctx, dpr, width: w, height: h } = s;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, w, h);

  // Graticule every 15°, the equator and the tropics a little brighter.
  ctx.lineWidth = 1;
  for (let lon = -180; lon <= 180; lon += 15) {
    const [x0, y0] = s.toScreen((lon + 180) / 360, 0);
    const [, y1] = s.toScreen((lon + 180) / 360, 1);
    ctx.strokeStyle = lon === 0 ? "rgba(125, 211, 252, 0.22)" : "rgba(125, 211, 252, 0.08)";
    ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x0, y1); ctx.stroke();
  }
  for (let lat = -75; lat <= 75; lat += 15) {
    const [x0, y0] = s.toScreen(0, (90 - lat) / 180);
    const [x1] = s.toScreen(1, (90 - lat) / 180);
    ctx.strokeStyle = lat === 0 ? "rgba(125, 211, 252, 0.22)" : "rgba(125, 211, 252, 0.08)";
    ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x1, y0); ctx.stroke();
  }

  // Airports.
  ctx.font = "600 10px ui-monospace, SFMono-Regular, Menlo, monospace";
  ctx.textBaseline = "middle";
  for (const a of s.airports) {
    const [x, y] = s.toScreen(a.x, a.y);
    if (x < -40 || y < -20 || x > w + 40 || y > h + 20) continue;
    ctx.fillStyle = "rgba(255, 255, 255, 0.85)";
    ctx.beginPath(); ctx.arc(x, y, 2.2, 0, Math.PI * 2); ctx.fill();
    if (s.zoom >= 1.6 || a.weight >= 4) {
      ctx.fillStyle = "rgba(226, 232, 240, 0.7)";
      ctx.fillText(a.code, x + 5, y);
    }
  }

  // The storm: an ellipse on the map (degrees of longitude shrink with latitude), pulsing.
  const st = s.storm;
  if (st.on) {
    const lat = 90 - st.y * 180;
    const [x, y] = s.toScreen(st.x, st.y);
    const wp = s.worldPx();
    const ry = st.r / 180 * wp / 2;
    const rx = st.r / Math.max(0.15, Math.cos(lat * Math.PI / 180)) / 360 * wp;
    const pulse = 0.5 + 0.5 * Math.sin(performance.now() / 300);
    const g = ctx.createRadialGradient(x, y, 0, x, y, Math.max(rx, ry));
    g.addColorStop(0, `rgba(168, 85, 247, ${0.32 + pulse * 0.1})`);
    g.addColorStop(0.7, "rgba(239, 68, 68, 0.16)");
    g.addColorStop(1, "rgba(239, 68, 68, 0)");
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(rx / Math.max(rx, ry), ry / Math.max(rx, ry));
    ctx.fillStyle = g;
    ctx.beginPath(); ctx.arc(0, 0, Math.max(rx, ry), 0, Math.PI * 2); ctx.fill();
    ctx.restore();
    ctx.setLineDash([6, 5]);
    ctx.lineDashOffset = -performance.now() / 60;
    ctx.strokeStyle = "rgba(248, 113, 113, 0.9)";
    ctx.lineWidth = 1.5;
    ctx.beginPath(); ctx.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2); ctx.stroke();
    ctx.setLineDash([]);
    ctx.fillStyle = "rgba(254, 226, 226, 0.95)";
    ctx.font = "700 11px system-ui, sans-serif";
    ctx.textAlign = "center";
    ctx.fillText("⛈", x, y);
    ctx.textAlign = "start";
  }

  // The tracked flight.
  if (s.tracked >= 0 && s.tracked < s.count) {
    const [x, y] = s.toScreen(s.positions[s.tracked * 2], s.positions[s.tracked * 2 + 1]);
    const t = performance.now() / 500;
    ctx.strokeStyle = "rgba(255, 255, 255, 0.95)";
    ctx.lineWidth = 1.5;
    ctx.beginPath(); ctx.arc(x, y, 9 + Math.sin(t * 2) * 2, 0, Math.PI * 2); ctx.stroke();
    ctx.strokeStyle = "rgba(255, 255, 255, 0.35)";
    ctx.beginPath(); ctx.arc(x, y, 18 + (t * 14) % 22, 0, Math.PI * 2); ctx.stroke();
    if (s.trackedLabel) {
      ctx.font = "700 12px system-ui, sans-serif";
      const text = s.trackedLabel;
      const tw = ctx.measureText(text).width;
      ctx.fillStyle = "rgba(15, 23, 42, 0.85)";
      ctx.fillRect(x + 14, y - 26, tw + 12, 20);
      ctx.fillStyle = "#f8fafc";
      ctx.fillText(text, x + 20, y - 16);
    }
  }
}
