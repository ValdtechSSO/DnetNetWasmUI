// Dnet ImageEditor browser module for NetWasm.UI: a port of Dnet.Blazor's dnet-image-editor.js and
// photon-init.js (ADR-0014). The editor functions below are Dnet.Blazor's, unchanged except where the
// interop differs:
//
//  * The image arrives as a view of the .NET stream's buffer (an IMemoryView), copied once into a
//    Uint8Array. For managed exports, JS copies the encoded parts into the caller's new buffer.
//    The original file and native encoder results use Blob readback. Nothing crosses as base64.
//  * Gesture notifications go to a callback that C# subscribes per editor (`subscribe`) instead of a
//    DotNetObjectReference, with the selection as a number array.
//  * Results cross as number arrays (selection, view) or plain arrays (source data, export result)
//    that the C# side maps by position, instead of objects deserialized by reflection.
//  * Dnet.Image runs in C#. Only explicit ImageEditorEngine.Photon users supply a separate module.
//
// Design notes of the original (read before changing anything here):
//
//  * The source of truth for the pixels is the <canvas> rendered by the
//    component, not the on-screen <img> that used to be re-read on every
//    operation. The image is decoded once, drawn once, and every later
//    operation works on that canvas, so nothing is re-encoded until the
//    user actually exports.
//  * The crop geometry lives in the DOM: the four --_crop-* custom
//    properties written on the crop container. JavaScript updates them
//    during a gesture and the component only commits the final rectangle, so a
//    drag or a resize never costs a JS -> .NET call per frame.
//  * Exports keep the resolution of the crop in source pixels: the preview
//    box is a preview, never the output size. Only the optional
//    MaxOutputDimension cap shrinks the result.

// ------------------------------------------------------------------ photon

// Loading is lazy on purpose: the module and its 1.8 MB wasm payload are only
// fetched when an operation actually needs a resample, or when the editor asks
// for it in the background once a picture is open. Nothing in the UI blocks on it.

let photonModule = null;
let photonPromise = null;

function photonUrl(file) {
    return new URL('_content/Dnet.NetWasm.ImageEditor/photon/' + file, document.baseURI).href;
}

async function initPhoton() {
    if (photonModule) {
        return photonModule;
    }

    if (photonPromise) {
        return photonPromise;
    }

    photonPromise = (async () => {
        try {
            const module = await import(photonUrl('photon_rs.js'));

            await module.default({ module_or_path: photonUrl('photon_rs_bg.wasm') });

            photonModule = module;

            return module;
        } catch (error) {
            console.error('Dnet.NetWasm: Photon WASM could not be initialized.', error);
            photonPromise = null;
            throw error;
        }
    })();

    return photonPromise;
}

async function getPhoton() {
    if (!photonModule) {
        await initPhoton();
    }

    return photonModule;
}

// ----------------------------------------------------------------- editor

const listeners = new Map();

function selectionArray(payload) {
    return [payload.left, payload.top, payload.width, payload.height,
        payload.outputLeft, payload.outputTop, payload.outputWidth, payload.outputHeight];
}

function viewArray(view) {
    return [view.sourceWidth, view.sourceHeight, view.zoom].concat(selectionArray(view.selection));
}

const api = (function () {
    'use strict';

    var editors = new Map();
    var initTokens = new Map();

    var DEFAULT_MIN_CROP = 50;
    var DEFAULT_PREVIEW_SIZE = 170;
    var NOTIFY_INTERVAL = 120;

    var JPEG = 'image/jpeg';
    var PNG = 'image/png';
    var WEBP = 'image/webp';

    var RESIZER_TYPES = [
        'top-left',
        'top-center',
        'top-right',
        'left-center',
        'right-center',
        'bottom-left',
        'bottom-center',
        'bottom-right'
    ];

    function clamp(value, min, max) {
        return Math.min(Math.max(value, min), max);
    }

    function round(value) {
        return Math.round(value);
    }

    function getState(id) {
        return editors.get(id) || null;
    }

    // ---------------------------------------------------------------- format

    function sniffFormat(bytes) {
        if (bytes.length > 8 &&
            bytes[0] === 0x89 && bytes[1] === 0x50 && bytes[2] === 0x4E && bytes[3] === 0x47) {
            return PNG;
        }

        if (bytes.length > 3 && bytes[0] === 0xFF && bytes[1] === 0xD8) {
            return JPEG;
        }

        if (bytes.length > 12 &&
            bytes[0] === 0x52 && bytes[1] === 0x49 && bytes[2] === 0x46 && bytes[3] === 0x46 &&
            bytes[8] === 0x57 && bytes[9] === 0x45 && bytes[10] === 0x42 && bytes[11] === 0x50) {
            return WEBP;
        }

        // Anything else (gif, bmp, avif, ...) is exported losslessly, which is
        // the only safe choice: it keeps transparency and never re-encodes
        // pixels the editor was not asked to change.
        return PNG;
    }

    function normalizeFormat(format) {
        if (!format) return null;

        var value = String(format).toLowerCase();

        if (value === 'jpeg' || value === 'jpg' || value === 'image/jpg') return JPEG;
        if (value === 'png' || value === 'image/png') return PNG;
        if (value === 'webp' || value === 'image/webp') return WEBP;

        return null;
    }

    function hasAlpha(format) {
        return format === PNG || format === WEBP;
    }

    // ---------------------------------------------------------------- decode

    async function decodeImage(bytes, format) {
        var blob = new Blob([bytes], { type: format });

        if (typeof createImageBitmap === 'function') {
            try {
                var bitmap = await createImageBitmap(blob);

                return {
                    image: bitmap,
                    width: bitmap.width,
                    height: bitmap.height,
                    release: function () { if (bitmap.close) bitmap.close(); }
                };
            } catch (error) {
                // Falls through to the <img> path below.
            }
        }

        var url = URL.createObjectURL(blob);

        try {
            var image = await new Promise(function (resolve, reject) {
                var element = new Image();
                element.onload = function () { resolve(element); };
                element.onerror = function () { reject(new Error('The selected image could not be decoded.')); };
                element.src = url;
            });

            return {
                image: image,
                width: image.naturalWidth || image.width,
                height: image.naturalHeight || image.height,
                release: function () { URL.revokeObjectURL(url); }
            };
        } catch (error) {
            URL.revokeObjectURL(url);
            throw error;
        }
    }

    // --------------------------------------------------------------- geometry

    // Crop rectangle in layout pixels, read straight from the DOM so it stays
    // correct through dialog animations, window resizes and reflows.
    function readCropRect(state) {
        var box = state.box;

        if (!box || !box.offsetWidth) {
            return null;
        }

        return {
            left: box.offsetLeft,
            top: box.offsetTop,
            width: box.offsetWidth,
            height: box.offsetHeight
        };
    }

    function writeCropVars(state, rect) {
        var container = state.container;

        if (!container) return;

        container.style.setProperty('--_crop-left', rect.left + 'px');
        container.style.setProperty('--_crop-top', rect.top + 'px');
        container.style.setProperty('--_crop-width', rect.width + 'px');
        container.style.setProperty('--_crop-height', rect.height + 'px');

        updateBadge(state, rect);
    }

    // The badge on the crop box reports the selection in source pixels, which is
    // also the size the export will have.
    function updateBadge(state, rect) {
        if (!state.label) return;

        // Same source as the panel fields, so both always agree.
        var crop = sourceRect(state, true);

        state.label.textContent = crop.width + ' \u00d7 ' + crop.height;
    }

    function displaySize(state) {
        var canvas = state.canvas;

        return {
            width: canvas.offsetWidth || canvas.width,
            height: canvas.offsetHeight || canvas.height
        };
    }

    // Maps the current selection (or the whole image) to source pixels.
    function sourceRect(state, useCrop) {
        var canvas = state.canvas;
        var display = displaySize(state);
        var rect = useCrop ? readCropRect(state) : null;

        if (!rect) {
            rect = { left: 0, top: 0, width: display.width, height: display.height };
        }

        var scaleX = canvas.width / Math.max(1, display.width);
        var scaleY = canvas.height / Math.max(1, display.height);

        var x = clamp(round(rect.left * scaleX), 0, Math.max(0, canvas.width - 1));
        var y = clamp(round(rect.top * scaleY), 0, Math.max(0, canvas.height - 1));

        return {
            x: x,
            y: y,
            width: clamp(round(rect.width * scaleX), 1, canvas.width - x),
            height: clamp(round(rect.height * scaleY), 1, canvas.height - y)
        };
    }

    function toNotifyPayload(state) {
        var rect = readCropRect(state);
        var crop = sourceRect(state, true);

        return {
            left: rect ? rect.left : 0,
            top: rect ? rect.top : 0,
            width: rect ? rect.width : 0,
            height: rect ? rect.height : 0,
            outputLeft: crop.x,
            outputTop: crop.y,
            outputWidth: crop.width,
            outputHeight: crop.height
        };
    }

    function notify(state, method, payload) {
        var listener = listeners.get(state.id);

        if (!listener) return;

        try {
            listener(method, payload ? selectionArray(payload) : []);
        } catch (error) {
            // The editor can be gone while a gesture is still in flight.
        }
    }

    // ---------------------------------------------------------------- preview

    // Fits the given source rectangle into the preview canvas without
    // allocating anything, so it is safe to run on every pointer frame. The
    // rectangle carries its own origin: drawing from (0, 0) would show the
    // top-left corner of the image instead of the selection.
    function drawPreview(state, source, rect) {
        var canvas = state.preview;

        if (!canvas || !rect.width || !rect.height) return;

        var box = state.previewBox;
        var ratio = Math.min(1, box.width / rect.width, box.height / rect.height);

        canvas.width = Math.max(1, round(rect.width * ratio));
        canvas.height = Math.max(1, round(rect.height * ratio));

        var context = canvas.getContext('2d');
        context.imageSmoothingEnabled = true;
        context.imageSmoothingQuality = 'high';
        context.clearRect(0, 0, canvas.width, canvas.height);
        context.drawImage(
            source,
            rect.x, rect.y, rect.width, rect.height,
            0, 0, canvas.width, canvas.height);
    }

    // The preview always shows the selection the crop box is framing. The box is
    // visible on screen, so previewing anything else reads as a mismatch.
    function refreshPreview(state) {
        if (!state.preview || !state.canvas.width) return;

        drawPreview(state, state.canvas, sourceRect(state, !state.layerEditing || state.layerCrop));
    }

    // ------------------------------------------------------------------- i/o

    function canvasToBlob(canvas, type, quality) {
        return new Promise(function (resolve, reject) {
            canvas.toBlob(function (blob) {
                if (blob) {
                    resolve(blob);
                } else {
                    reject(new Error('The image could not be encoded as ' + type + '.'));
                }
            }, type, quality);
        });
    }

    function exportPlan(state, work, format) {
        return {
            state, work, format,
            quality: clamp(round(state.outputQuality), 1, 100),
            ...exportDimensions(state, work.width, work.height)
        };
    }

    function finish(plan, result) {
        const { state, work, format, width, height } = plan;
        if (getState(state.id) !== state) throw new Error('The image editor was closed during export.');
        state.pendingResult = result;
        drawPreview(state, work, { x: 0, y: 0, width: work.width, height: work.height });
        // The file and preview now own their copies. Release the full-size
        // backing store before another export can allocate a new work canvas.
        work.width = 0;
        return [width, height, format, result.size];
    }

    async function encodeNative(plan) {
        const { work, format, quality } = plan;
        const blob = await canvasToBlob(work, format, hasAlpha(format) ? undefined : quality / 100);
        return finish(plan, blob);
    }

    async function encodePhoton(plan) {
        const { work, format, width, height, quality } = plan;
        if (width === work.width && height === work.height) return encodeNative(plan);
        const photon = await getPhoton();
        const image = photon.open_image(work, work.getContext('2d'));
        try {
            const resized = photon.resize(image, width, height, photon.SamplingFilter.Lanczos3);
            try {
                const bytes = format === PNG ? resized.get_bytes()
                    : format === WEBP ? resized.get_bytes_webp() : resized.get_bytes_jpeg(quality);
                return finish(plan, new Blob([bytes], { type: format }));
            } finally {
                resized.free();
            }
        } finally {
            image.free();
        }
    }

    // ------------------------------------------------------------------- zoom

    // A zoom of 1 shows one source pixel per CSS pixel. The editor opens fitted
    // to the stage, so the initial factor is computed rather than assumed.
    function fitZoom(state) {
        var viewport = state.viewport;

        if (!viewport || !viewport.clientWidth || !viewport.clientHeight) return 1;

        return Math.min(1, viewport.clientWidth / state.canvas.width, viewport.clientHeight / state.canvas.height);
    }

    // The canvas drives its own display size; the stage scrolls when the zoomed
    // picture no longer fits, and the crop rectangle keeps its own coordinates.
    function applyFitZoom(state) {
        state.zoom = fitZoom(state);
        applyZoom(state);

        // The first pass can still see the scrollbars of the previous zoom, so
        // the fit is measured again once they are gone.
        state.zoom = fitZoom(state);
        applyZoom(state);
    }

    function applyZoom(state) {
        var canvas = state.canvas;

        canvas.style.maxWidth = 'none';
        canvas.style.maxHeight = 'none';
        canvas.style.width = Math.max(1, round(canvas.width * state.zoom)) + 'px';
        canvas.style.height = Math.max(1, round(canvas.height * state.zoom)) + 'px';
    }

    function clampCrop(state) {
        var current = readCropRect(state);

        if (!current) return;

        var display = displaySize(state);
        var board = { width: display.width, height: display.height };

        writeCropVars(state, clampToBoard({
            left: current.left,
            top: current.top,
            width: Math.max(1, Math.min(current.width, board.width)),
            height: Math.max(1, Math.min(current.height, board.height))
        }, board));
    }

    function viewState(state) {
        return {
            sourceWidth: state.canvas.width,
            sourceHeight: state.canvas.height,
            zoom: state.zoom,
            selection: toNotifyPayload(state)
        };
    }

    // Keeps the selection on its locked ratio: the edges the gesture does not
    // move stay where they are, and the locked size shrinks proportionally when
    // it would not fit the picture.
    function withAspect(rect, mode, aspect, minWidth, minHeight, board) {
        var width = rect.width;
        var height = rect.height;
        var right = rect.left + rect.width;
        var bottom = rect.top + rect.height;
        var centerX = rect.left + rect.width / 2;
        var centerY = rect.top + rect.height / 2;

        if (mode === 'top-center' || mode === 'bottom-center') {
            width = height * aspect;
        } else {
            height = width / aspect;
        }

        if (width < minWidth) {
            width = minWidth;
            height = width / aspect;
        }

        if (height < minHeight) {
            height = minHeight;
            width = height * aspect;
        }

        var factor = Math.min(1, board.width / width, board.height / height);

        width *= factor;
        height *= factor;

        var left = mode.indexOf('left') >= 0
            ? right - width
            : mode.indexOf('right') >= 0 ? rect.left : centerX - width / 2;

        var top = mode.indexOf('top') >= 0
            ? bottom - height
            : mode.indexOf('bottom') >= 0 ? rect.top : centerY - height / 2;

        return {
            left: clamp(left, 0, Math.max(0, board.width - width)),
            top: clamp(top, 0, Math.max(0, board.height - height)),
            width: width,
            height: height
        };
    }

    // --------------------------------------------------------------- gestures

    function clampToBoard(rect, board) {
        return {
            left: clamp(rect.left, 0, Math.max(0, board.width - rect.width)),
            top: clamp(rect.top, 0, Math.max(0, board.height - rect.height)),
            width: rect.width,
            height: rect.height
        };
    }

    function computeRect(mode, start, deltaX, deltaY, minWidth, minHeight, board) {
        var left = start.left;
        var top = start.top;
        var width = start.width;
        var height = start.height;

        var right = start.left + start.width;
        var bottom = start.top + start.height;

        switch (mode) {
            case 'move':
                return clampToBoard({
                    left: start.left + deltaX,
                    top: start.top + deltaY,
                    width: width,
                    height: height
                }, board);
            case 'top-left':
                left = clamp(start.left + deltaX, 0, Math.max(0, right - minWidth));
                top = clamp(start.top + deltaY, 0, Math.max(0, bottom - minHeight));
                width = right - left;
                height = bottom - top;
                break;
            case 'top-center':
                top = clamp(start.top + deltaY, 0, Math.max(0, bottom - minHeight));
                height = bottom - top;
                break;
            case 'top-right':
                top = clamp(start.top + deltaY, 0, Math.max(0, bottom - minHeight));
                height = bottom - top;
                width = clamp(start.width + deltaX, Math.min(minWidth, board.width), board.width - start.left);
                break;
            case 'left-center':
                left = clamp(start.left + deltaX, 0, Math.max(0, right - minWidth));
                width = right - left;
                break;
            case 'right-center':
                width = clamp(start.width + deltaX, Math.min(minWidth, board.width), board.width - start.left);
                break;
            case 'bottom-left':
                left = clamp(start.left + deltaX, 0, Math.max(0, right - minWidth));
                width = right - left;
                height = clamp(start.height + deltaY, Math.min(minHeight, board.height), board.height - start.top);
                break;
            case 'bottom-center':
                height = clamp(start.height + deltaY, Math.min(minHeight, board.height), board.height - start.top);
                break;
            case 'bottom-right':
                width = clamp(start.width + deltaX, Math.min(minWidth, board.width), board.width - start.left);
                height = clamp(start.height + deltaY, Math.min(minHeight, board.height), board.height - start.top);
                break;
            default:
                break;
        }

        return { left: left, top: top, width: width, height: height };
    }

    function startGesture(state, event, mode) {
        if (event.pointerType === 'mouse' && event.button !== 0) return;

        event.preventDefault();

        var target = event.currentTarget;
        var start = readCropRect(state);

        if (!start) return;

        var startX = event.clientX;
        var startY = event.clientY;
        var pointerId = event.pointerId;
        var current = start;
        var started = false;
        var frame = null;
        var lastNotify = 0;
        var latest = { x: startX, y: startY };

        var isMove = mode === 'move';
        var startMethod = isMove ? 'OnDragStart' : 'OnResizeStart';
        var moveMethod = isMove ? 'OnDrag' : 'OnResize';
        var endMethod = isMove ? 'OnDragEnd' : 'OnResizeEnd';

        if (target.setPointerCapture) {
            try { target.setPointerCapture(pointerId); } catch (error) { /* capture is optional */ }
        }

        if (state.activeGestureCleanup) {
            state.activeGestureCleanup();
        }

        function cleanupGesture() {
            target.removeEventListener('pointermove', onPointerMove);
            target.removeEventListener('pointerup', onPointerUp);
            target.removeEventListener('pointercancel', onPointerUp);

            if (frame !== null) {
                window.cancelAnimationFrame(frame);
                frame = null;
            }

            if (state.activeGestureCleanup === cleanupGesture) {
                state.activeGestureCleanup = null;
            }
        }

        function apply() {
            if (!state.board) return;
            var board = { width: state.board.clientWidth, height: state.board.clientHeight };

            current = computeRect(
                mode,
                start,
                latest.x - startX,
                latest.y - startY,
                state.minCropWidth,
                state.minCropHeight,
                board);

            if (state.aspect) {
                current = withAspect(current, mode, state.aspect, state.minCropWidth, state.minCropHeight, board);
            }

            writeCropVars(state, current);

            if (!started) {
                started = true;
                notify(state, startMethod);
            }

            var now = Date.now();

            if (now - lastNotify >= NOTIFY_INTERVAL) {
                lastNotify = now;
                notify(state, moveMethod, toNotifyPayload(state));
            }
        }

        function onPointerMove(moveEvent) {
            if (moveEvent.pointerId !== pointerId || !state.board) return;

            moveEvent.preventDefault();

            latest = { x: moveEvent.clientX, y: moveEvent.clientY };

            if (frame !== null) return;

            frame = window.requestAnimationFrame(function () {
                frame = null;
                if (!state.board) return;
                apply();
                refreshPreview(state);
            });
        }

        function onPointerUp(upEvent) {
            if (upEvent.pointerId !== pointerId) return;

            var pendingFrame = frame !== null;
            cleanupGesture();

            if (!state.board) return;

            if (pendingFrame) {
                apply();
            }

            if (!started) return;

            refreshPreview(state);
            notify(state, endMethod, toNotifyPayload(state));
        }

        state.activeGestureCleanup = cleanupGesture;
        target.addEventListener('pointermove', onPointerMove);
        target.addEventListener('pointerup', onPointerUp);
        target.addEventListener('pointercancel', onPointerUp);
    }

    function attachGesture(state, element, mode) {
        var handler = function (event) { startGesture(state, event, mode); };

        element.addEventListener('pointerdown', handler);

        state.cleanup.push(function () {
            element.removeEventListener('pointerdown', handler);
        });
    }

    function handleViewportResize(state) {
        if (state.resizeFrame !== null) return;

        state.resizeFrame = window.requestAnimationFrame(function () {
            state.resizeFrame = null;

            clampCrop(state);
            refreshPreview(state);
        });
    }

    // ---------------------------------------------------------------- public

    return {

        setFocus: function (element) {
            if (element) element.focus();
        },

        getBoundingClientRect: function (elementRef) {
            return elementRef.getBoundingClientRect();
        },

        /**
         * Decodes the source image into the editor canvas and returns the
         * geometry the component needs to render its chrome.
         */
        initializeSource: async function (id, bytes, canvas, preview, viewport, options) {
            if (getState(id)) {
                api.dispose(id);
            }

            var token = {};
            initTokens.set(id, token);
            options = options || {};

            var format = sniffFormat(bytes);
            var decoded = await decodeImage(bytes, format);
            if (initTokens.get(id) !== token) {
                decoded.release();
                return null;
            }
            initTokens.delete(id);

            // Assigning width/height also clears the canvas, so a re-opened
            // dialog can never show stale pixels.
            canvas.width = decoded.width;
            canvas.height = decoded.height;
            canvas.getContext('2d').drawImage(decoded.image, 0, 0, decoded.width, decoded.height);
            decoded.release();

            var state = {
                id: id,
                canvas: canvas,
                preview: preview,
                viewport: viewport,
                label: null,
                aspect: null,
                zoom: 1,
                previewBox: {
                    width: options.previewWidth > 0 ? options.previewWidth : DEFAULT_PREVIEW_SIZE,
                    height: options.previewHeight > 0 ? options.previewHeight : DEFAULT_PREVIEW_SIZE
                },
                board: null,
                container: null,
                box: null,
                sourceFormat: format,
                minCropWidth: options.minCropWidth > 0 ? options.minCropWidth : DEFAULT_MIN_CROP,
                minCropHeight: options.minCropHeight > 0 ? options.minCropHeight : DEFAULT_MIN_CROP,
                managed: options.managed,
                maxOutputDimension: options.maxOutputDimension > 0 ? options.maxOutputDimension : 0,
                outputFormat: normalizeFormat(options.outputFormat),
                outputQuality: options.outputQuality > 0 ? options.outputQuality : 95,
                originalBlob: new Blob([bytes], { type: format }),
                pendingResult: null,
                scratch: document.createElement('canvas'),
                cleanup: [],
                activeGestureCleanup: null,
                resizeFrame: null
            };

            editors.set(id, state);

            // The picture opens fitted to the stage, which is the zoom the
            // percentage shows from the first render on.
            applyFitZoom(state);

            var display = displaySize(state);
            var cropWidth = round(Math.max(state.minCropWidth, Math.min(100, display.width)));
            var cropHeight = round(Math.max(state.minCropHeight, Math.min(100, display.height)));

            state.crop = {
                left: round(Math.max(0, (display.width - cropWidth) / 2)),
                top: round(Math.max(0, (display.height - cropHeight) / 2)),
                width: cropWidth,
                height: cropHeight
            };

            return {
                sourceWidth: decoded.width,
                sourceHeight: decoded.height,
                sourceFormat: format,
                zoom: state.zoom,
                displayWidth: display.width,
                displayHeight: display.height,
                cropLeft: state.crop.left,
                cropTop: state.crop.top,
                cropWidth: state.crop.width,
                cropHeight: state.crop.height
            };
        },

        /**
         * Wires the crop rectangle to the rendered overlay. Called once the
         * component has rendered the crop chrome.
         */
        attachCrop: function (id, board, container, box, label) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            state.board = board;
            state.container = container;
            state.box = box;
            state.label = label;

            writeCropVars(state, state.crop);
            attachGesture(state, box, 'move');

            for (var index = 0; index < RESIZER_TYPES.length; index++) {
                var element = container.querySelector('.dnet-crop-box-resizer-' + RESIZER_TYPES[index]);

                if (element) {
                    attachGesture(state, element, RESIZER_TYPES[index]);
                }
            }

            var onViewportResize = function () { handleViewportResize(state); };
            window.addEventListener('resize', onViewportResize);
            state.cleanup.push(function () { window.removeEventListener('resize', onViewportResize); });

            refreshPreview(state);

            return toNotifyPayload(state);
        },

        /**
         * Mirrors the working image. The flip is applied to the raw pixels of
         * the canvas, so any number of flips survives without the
         * generational quality loss of re-encoding on every click.
         */
        flip: function (id, horizontal) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            var canvas = state.canvas;
            var width = canvas.width;
            var height = canvas.height;
            state.layers?.cancel();
            var scratch = state.scratch;
            startReductionWorker(state, width, height);

            scratch.width = width;
            scratch.height = height;

            var scratchContext = scratch.getContext('2d');
            scratchContext.clearRect(0, 0, width, height);
            scratchContext.drawImage(canvas, 0, 0);

            var context = canvas.getContext('2d');
            context.save();
            context.setTransform(1, 0, 0, 1, 0, 0);
            context.clearRect(0, 0, width, height);
            context.translate(horizontal ? width : 0, horizontal ? 0 : height);
            context.scale(horizontal ? -1 : 1, horizontal ? 1 : -1);
            context.drawImage(scratch, 0, 0);
            context.restore();
            scratch.width = 0;

            releaseLayers(state);
            invalidateExport(state);
            refreshPreview(state);
        },

        /** Applies a zoom factor and reports the view back to the component. */
        setZoom: function (id, factor) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            var fit = fitZoom(state);
            var previous = state.zoom;
            var current = readCropRect(state);

            state.zoom = clamp(factor, Math.max(0.02, fit / 4), 8);
            applyZoom(state);

            // Zooming changes how many source pixels a CSS pixel covers, so the
            // rectangle is scaled with the picture: the framed region stays the
            // same instead of shrinking under the cursor.
            if (current && previous > 0) {
                var ratio = state.zoom / previous;

                writeCropVars(state, clampToBoard({
                    left: current.left * ratio,
                    top: current.top * ratio,
                    width: current.width * ratio,
                    height: current.height * ratio
                }, displaySize(state)));
            }
            else {
                clampCrop(state);
            }

            refreshPreview(state);

            return viewState(state);
        },

        /** Locks the selection to a ratio (width / height) or releases it. */
        setAspectRatio: function (id, ratio) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            state.aspect = ratio > 0 ? ratio : null;

            if (state.aspect) {
                var current = readCropRect(state);
                var board = displaySize(state);

                if (current) {
                    writeCropVars(state, withAspect(
                        current,
                        'bottom-right',
                        state.aspect,
                        state.minCropWidth,
                        state.minCropHeight,
                        board));
                }
            }

            refreshPreview(state);

            return toNotifyPayload(state);
        },

        /**
         * Moves the selection to an explicit rectangle given in source pixels,
         * which is what the panel fields use.
         */
        setCropInSource: function (id, x, y, width, height) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            var canvas = state.canvas;
            var display = displaySize(state);
            var scaleX = canvas.width / Math.max(1, display.width);
            var scaleY = canvas.height / Math.max(1, display.height);

            var rect = clampToBoard({
                left: (x || 0) / scaleX,
                top: (y || 0) / scaleY,
                width: Math.max(1, (width || 1) / scaleX),
                height: Math.max(1, (height || 1) / scaleY)
            }, display);

            if (state.aspect) {
                rect = withAspect(rect, 'bottom-right', state.aspect, state.minCropWidth, state.minCropHeight, display);
            }

            writeCropVars(state, rect);
            refreshPreview(state);

            return toNotifyPayload(state);
        },

        /** Turns the picture a quarter turn, swapping its dimensions. */
        rotate: function (id, clockwise) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            var canvas = state.canvas;
            var width = canvas.width;
            var height = canvas.height;
            state.layers?.cancel();
            var scratch = state.scratch;
            startReductionWorker(state, width, height);

            scratch.width = width;
            scratch.height = height;

            var scratchContext = scratch.getContext('2d');
            scratchContext.clearRect(0, 0, width, height);
            scratchContext.drawImage(canvas, 0, 0);

            canvas.width = height;
            canvas.height = width;

            var context = canvas.getContext('2d');
            context.save();
            context.translate(canvas.width / 2, canvas.height / 2);
            context.rotate(clockwise ? Math.PI / 2 : -Math.PI / 2);
            context.drawImage(scratch, -width / 2, -height / 2);
            context.restore();
            scratch.width = 0;

            releaseLayers(state);
            invalidateExport(state);
            applyZoom(state);
            clampCrop(state);
            refreshPreview(state);

            return viewState(state);
        },

        /**
         * Applies the selection to the working image. The canvas keeps only the
         * selected pixels, which is a lossless copy, and the crop box goes back
         * to framing the whole picture.
         */
        cropToSelection: function (id) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            var canvas = state.canvas;
            state.layers?.cancel();
            var source = sourceRect(state, true);
            startReductionWorker(state, source.width, source.height);
            var region = document.createElement('canvas');

            region.width = source.width;
            region.height = source.height;
            region.getContext('2d').drawImage(
                canvas,
                source.x, source.y, source.width, source.height,
                0, 0, source.width, source.height);

            canvas.width = source.width;
            canvas.height = source.height;

            var context = canvas.getContext('2d');
            context.clearRect(0, 0, canvas.width, canvas.height);
            context.drawImage(region, 0, 0);
            region.width = 0;

            releaseLayers(state);
            invalidateExport(state);
            applyFitZoom(state);

            var display = displaySize(state);

            state.crop = {
                left: 0,
                top: 0,
                width: round(display.width),
                height: round(display.height)
            };

            writeCropVars(state, state.crop);
            refreshPreview(state);

            return viewState(state);
        },

        /** Returns to the untouched picture: original pixels, fitted zoom, centred selection. */
        reset: async function (id) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            stopWorkers(state);
            // The original bytes are still at hand, so the reset is a real undo
            // of every crop, flip and quarter turn made so far.
            var decoded = await decodeImage(new Uint8Array(await state.originalBlob.arrayBuffer()), state.sourceFormat);
            var canvas = state.canvas;

            canvas.width = decoded.width;
            canvas.height = decoded.height;
            canvas.getContext('2d').drawImage(decoded.image, 0, 0, decoded.width, decoded.height);
            decoded.release();

            releaseLayers(state);
            invalidateExport(state);
            state.aspect = null;
            applyFitZoom(state);

            var display = displaySize(state);
            var cropWidth = round(Math.min(Math.max(state.minCropWidth, Math.min(100, display.width)), display.width));
            var cropHeight = round(Math.min(Math.max(state.minCropHeight, Math.min(100, display.height)), display.height));

            state.crop = {
                left: round(Math.max(0, (display.width - cropWidth) / 2)),
                top: round(Math.max(0, (display.height - cropHeight) / 2)),
                width: cropWidth,
                height: cropHeight
            };

            writeCropVars(state, state.crop);
            refreshPreview(state);

            return viewState(state);
        },

        finish, encodeNative, encodePhoton, getState, refreshPreview, notify,
        projectView(state) {
            state.aspect = null;
            applyFitZoom(state);
            const {width,height} = displaySize(state);
            state.crop = {left:0, top:0, width, height};
            writeCropVars(state,state.crop);
            refreshPreview(state);
            return viewState(state);
        },

        // Both engines share the selection, alpha compositing, sizing, preview and file lifetime.
        prepareExport: function (id, useCrop) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            state.layers?.cancel();
            if (state.exportJob) stopWorkers(state);
            var source = sourceRect(state, useCrop !== false);
            var format = state.outputFormat || state.sourceFormat;
            startReductionWorker(state, source.width, source.height);
            var work = document.createElement('canvas');

            work.width = source.width;
            work.height = source.height;

            var context = work.getContext('2d', { willReadFrequently: true });

            // JPEG has no alpha channel: without this, transparent pixels come
            // out black.
            if (!hasAlpha(format)) {
                context.fillStyle = '#ffffff';
                context.fillRect(0, 0, work.width, work.height);
            }

            context.drawImage(state.canvas, source.x, source.y, source.width, source.height, 0, 0, source.width, source.height);

            return exportPlan(state, work, format);
        },

        /**
         * Hands the encoded result (or the untouched original bytes when the
         * user changed nothing) back to .NET as a stream.
         */
        getResultStream: function (id) {
            var state = getState(id);

            if (!state) throw new Error('The image editor is not initialized.');

            return state.pendingResult || state.originalBlob;
        },

        dispose: function (id) {
            initTokens.delete(id);
            var state = getState(id);

            if (!state) return;

            if (state.activeGestureCleanup) {
                state.activeGestureCleanup();
            }

            releaseLayers(state);
            state.cleanup.forEach(function (remove) { remove(); });

            if (state.resizeFrame !== null) {
                window.cancelAnimationFrame(state.resizeFrame);
            }

            stopWorkers(state);
            state.pendingResult = null;
            state.originalBlob = null;
            state.canvas = null;
            state.box = null;
            state.board = null;
            state.container = null;
            state.preview = null;
            state.viewport = null;
            state.label = null;

            editors.delete(id);
        }
    };
})();

// ------------------------------------------------------------- [JSImport]

export async function initializeSource(id, image, canvas, preview, viewport,
    previewWidth, previewHeight, minCropWidth, minCropHeight, maxOutputDimension, outputFormat, outputQuality, managed) {
    // The view reads the .NET buffer in place: copy it before the first await, then let it go.
    const bytes = image.slice();
    image.dispose();

    const source = await api.initializeSource(id, bytes, canvas, preview, viewport, {
        previewWidth, previewHeight, minCropWidth, minCropHeight, maxOutputDimension, outputFormat, outputQuality, managed
    });

    if (!source) return [0, 0, '', 1, 0, 0, 0, 0, 0, 0];

    return [source.sourceWidth, source.sourceHeight, source.sourceFormat, source.zoom,
        source.displayWidth, source.displayHeight, source.cropLeft, source.cropTop, source.cropWidth, source.cropHeight];
}

export function subscribe(id, listener) {
    listeners.set(id, listener);

    return {
        dispose() {
            if (listeners.get(id) === listener) listeners.delete(id);
        }
    };
}

export function attachCrop(id, board, container, box, label) {
    return selectionArray(api.attachCrop(id, board, container, box, label));
}

export function setZoom(id, factor) {
    return viewArray(api.setZoom(id, factor));
}

export function setAspectRatio(id, ratio) {
    return selectionArray(api.setAspectRatio(id, ratio));
}

export function setCropInSource(id, x, y, width, height) {
    return selectionArray(api.setCropInSource(id, x, y, width, height));
}

export function rotate(id, clockwise) {
    return viewArray(api.rotate(id, clockwise));
}

export function cropToSelection(id) {
    return viewArray(api.cropToSelection(id));
}

export async function reset(id) {
    return viewArray(await api.reset(id));
}

export function flip(id, horizontal) {
    api.flip(id, horizontal);
}

export function exportImage(id, useCrop) {
    return api.encodePhoton(api.prepareExport(id, useCrop));
}

// A pool belongs to one editor. Each worker accepts one request at a time.
// The main thread keeps the work canvas until the entire file is ready so
// the sequential path can reuse the same snapshot if startup is blocked.
let workerPolicy;

function processorUrl() {
    const url = new URL('_content/Dnet.NetWasm.ImageEditor/worker/dispatch.mjs', document.baseURI);
    if (url.origin !== location.origin) throw Error('Image workers require a same-origin URL.');
    return url;
}

function createExportWorker() {
    const url = processorUrl();
    const script = globalThis.trustedTypes
        ? (workerPolicy ??= trustedTypes.createPolicy('dnet-image-worker', {
            createScriptURL: () => url.href
        })).createScriptURL('')
        : url;
    const worker = new Worker(script, { type: 'module', name: 'Dnet.Image' });
    let pending, failed;
    function fail(error) {
        failed = error;
        if (!pending) return;
        clearTimeout(pending.timer);
        pending.reject(error);
        pending = null;
    }
    worker.onerror = event => {
        event.preventDefault();
        fail(Error(event.message || 'Image worker unavailable.'));
    };
    worker.onmessageerror = () => fail(Error('Invalid image worker response.'));
    worker.onmessage = ({ data }) => {
        if (!pending) return;
        if (!data?.result) return fail(Error(data?.error || 'Invalid image worker response.'));
        clearTimeout(pending.timer);
        pending.resolve(data.result);
        pending = null;
    };
    return {
        run(type, args, buffer, returnInput = false) {
            if (failed) return Promise.reject(failed);
            return new Promise((resolve, reject) => {
                const timer = setTimeout(() => fail(Error('Image worker timed out.')), 30000);
                pending = { resolve, reject, timer };
                worker.postMessage({ type, args, buffer, returnInput }, buffer ? [buffer] : []);
            });
        },
        close() {
            fail(Error('Image worker closed.'));
            worker.terminate();
        }
    };
}

// Start one processor on the first pixel edit that would require reduction.
// Defer any extra workers until export, when the final crop is known.
function startReductionWorker(state, width, height) {
    if (!state.managed || !state.maxOutputDimension || Math.max(width, height) <= state.maxOutputDimension ||
        state.workersBlocked || state.workers?.length || state.exportJob || typeof Worker !== 'function') return;
    const plan = exportDimensions(state, width, height);
    if (!canUseWorkers(width * height, plan.width, plan.height)) return;
    try {
        state.workers = [createExportWorker()];
        state.workerTimer = setTimeout(() => stopWorkers(state), 30000);
    } catch {
        // A blocked Worker must not prevent a synchronous edit or a local export.
        state.workersBlocked = true;
    }
}

function exportDimensions(state, width, height) {
    const longest = Math.max(width, height);
    const scale = state.maxOutputDimension > 0 && longest > state.maxOutputDimension
        ? state.maxOutputDimension / longest : 1;
    return { width: Math.max(1, Math.round(width * scale)), height: Math.max(1, Math.round(height * scale)) };
}

// A complete RGBA frame below the 2 MiB band budget can be handed to the
// local AOT processor directly. Keep an existing worker warm across crops.
const bandPixels = 512 * 1024;
function canUseWorkers(sourcePixels, width, height, warm = false) {
    return (warm || sourcePixels > bandPixels) && 6 * sourcePixels / height <= 2 * 1024 * 1024 && width * height <= 12_000_000;
}

function stopWorkers(state) {
    clearTimeout(state.workerTimer);
    state.exportJob = null;
    for (const worker of state.workers ?? []) worker.close();
    state.workers = [];
    if (state.local) {
        void state.local.close();
        state.local = null;
    }
}

function invalidateExport(state) {
    if (state.exportJob) stopWorkers(state);
    state.pendingResult = null;
}

// A failed worker startup must not change the result. The fallback runs
// the same separately published AOT module with bounded Canvas reads.
async function processImage(state, count, parallel, local) {
    if (state.exportJob) stopWorkers(state);
    clearTimeout(state.workerTimer);
    const job = state.exportJob = {};
    const current = () => {
        if (state.exportJob !== job) throw Error('Image processing was cancelled.');
    };
    try {
        if (count && typeof Worker === 'function' && !state.workersBlocked) {
            const workers = state.workers ??= [];
            try {
                while (workers.length > count) workers.pop().close();
                while (workers.length < count) workers.push(createExportWorker());
                const result = await parallel(workers.slice(), current);
                current();
                return result;
            } catch (error) {
                current();
                for (const worker of workers) worker.close();
                state.workers = [];
                state.workersBlocked = true;
            }
        }
        if (!state.local) {
            const module = await import(processorUrl().href);
            current();
            const processor = await module.createProcessor();
            if (state.exportJob !== job) {
                await processor.close();
                throw Error('Image processing was cancelled.');
            }
            state.local = processor;
        }
        return local(state.local);
    } finally {
        if (state.exportJob === job) {
            state.exportJob = null;
            state.workerTimer = setTimeout(() => stopWorkers(state), 30000);
        }
    }
}

function releaseGpu(state) {
    state.gpuPhoto?.close();
    state.gpuPhoto = null;
}

function releaseLayers(state) {
    releaseGpu(state);
    state.unadjusted = null;
    state.layers?.close();
    state.layers = null;
    state.layerEditing = false;
    state.layerJob = null;
    if (state.canvas) state.canvas.style.removeProperty("touch-action");
}

export function setLayerMode(id, editing, crop, selected) {
    const state = api.getState(id);
    if (!state) return;
    const refresh = state.layerEditing !== editing || state.layerCrop !== crop;
    state.layers?.cancel();
    state.layerEditing = editing;
    state.layerCrop = crop;
    state.selectedLayer = selected;
    if (editing) state.canvas.style.touchAction = "none";
    else state.canvas.style.removeProperty("touch-action");
    if (refresh) api.refreshPreview(state);
}

function layerModule() {
    const url = new URL("_content/Dnet.NetWasm.ImageEditor/layers/layer-session.mjs", document.baseURI);
    if (url.origin !== location.origin) throw Error("Expected a same-origin layer module.");
    return import(url.href);
}

async function startSession(state, staged) {
    const token = state.layerJob = {};
    const { createLayers } = await layerModule();
    if (token !== state.layerJob) throw Error("Layer editing was cancelled.");
    const session = await createLayers(state, () => {
        invalidateExport(state);
        api.refreshPreview(state);
    }, (index, left, top) => api.notify(state, "OnLayerMove", {
        left, top, width:index, height:0, outputLeft:0, outputTop:0, outputWidth:0, outputHeight:0
    }), staged);
    if (token !== state.layerJob) {
        session.close();
        throw Error("Layer editing was cancelled.");
    }
    return session;
}

export function rememberPhoto(id) {
    const state = api.getState(id);
    if (!state?.canvas || state.unadjusted) return;
    const source = state.layers?.photo ?? state.canvas;
    const saved = document.createElement('canvas');
    saved.width = source.width;
    saved.height = source.height;
    saved.getContext('2d').drawImage(source,0,0);
    state.unadjusted = saved;
}

export function revertPhoto(id) {
    const state = api.getState(id);
    if (!state?.unadjusted) return;
    state.layers?.cancel();
    releaseGpu(state);
    const context = (state.layers?.photo ?? state.canvas).getContext('2d');
    context.save();
    try {
        context.globalCompositeOperation = "copy";
        context.drawImage(state.unadjusted,0,0);
    } finally { context.restore(); }
    state.unadjusted = null;
    delete state.canvas.dataset.imageBackend;
    state.layers?.refresh();
    invalidateExport(state);
    api.refreshPreview(state);
}

export async function saveProject(id) {
    const state = api.getState(id);
    const {saveFile} = await layerModule();
    if (!state?.canvas) return;
    if (state.layers) state.layers.save();
    else saveFile(state.canvas, [], [], state.unadjusted);
}

export function projectView(id) { return viewArray(api.projectView(api.getState(id))); }

export async function openProject(id, stamps) {
    const state = api.getState(id);
    const file = await new Promise(resolve => {
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = '.dnetimage';
        input.oncancel = () => resolve(null);
        input.onchange = () => resolve(input.files[0]);
        input.click();
    });
    if (!file || !state?.canvas) return [];
    const {readFile} = await layerModule();
    const {base, sources, geometry, result, unadjusted} = await readFile(file, stamps);
    if (!state.canvas) return [];
    // Stage rendering separately. Invalid input leaves the photo and history untouched.
    const session = await startSession(state,base);
    try { session.update(sources,geometry); }
    catch (error) { session.close(); throw error; }
    releaseGpu(state);
    state.layers?.close();
    session.activate();
    state.unadjusted = unadjusted;
    delete state.canvas.dataset.imageBackend;
    state.layers = session;
    invalidateExport(state);
    return result;
}

export async function setLayers(id, sources, geometry) {
    const state = api.getState(id);
    if (!state || !state.board) throw Error("The image editor is not ready.");
    if (!state.layers && !sources.length) return;
    if (!state.layers) state.layers = await startSession(state);
    state.layers.update(sources, geometry);
    if (!sources.length) {
        state.layers.close();
        state.layers = null;
    }
}

export async function applyPreset(id, exposure, temperature, black, white, gamma, radius, sobel, preferWebGpu) {
    const state = api.getState(id);
    if (!state) throw Error('The image editor is not initialized.');
    const { width, height } = state.canvas;
    const source = state.layers?.photo ?? state.canvas;
    const context = source.getContext('2d');
    state.layers?.cancel();
    const run = (w,h,read,pointOnly = false) => {
        const edit = processor => processor.run('edit',
            [w, h, exposure, temperature, black, white, gamma, pointOnly ? 0 : radius, !pointOnly && sobel], read());
        return processImage(state, 1, workers => edit(workers[0]), edit);
    };
    let bitmap;
    if (preferWebGpu && navigator.gpu && radius >= 0 && radius <= 16) {
        try {
            const url = new URL("_content/Dnet.NetWasm.ImageEditor/gpu/image-gpu.mjs",document.baseURI);
            if (url.origin !== location.origin) throw Error("Expected a same-origin GPU module.");
            const gpu = await import(url.href);
            if (api.getState(id) !== state) return;
            // Compose the identical C# point operations on a 1 KiB ramp instead of transferring the photo.
            const points = exposure || temperature || black || white !== 255 || gamma !== 1;
            const table = points ? await run(256,1,() => {
                const ramp = new Uint8Array(1024);
                for (let i=0; i<256; i++) ramp.set([i,i,i,255],4*i);
                return ramp.buffer;
            }, true) : null;
            if (api.getState(id) !== state) return;
            const surface = state.gpuPhoto ?? await gpu.createPhotoSurface(source);
            if (api.getState(id) !== state) { surface.close(); return; }
            state.gpuPhoto = surface;
            bitmap = await surface.apply(table,radius,sobel);
            if (sobel) state.gpuPhoto = null;
        } catch (error) {
            releaseGpu(state);
            if (api.getState(id) !== state) return;
            console.info("Dnet.Image WebGPU fallback",error.message);
        }
    }
    if (bitmap) {
        try {
            if (api.getState(id) !== state) return;
            context.save();
            try {
                context.globalCompositeOperation = "copy";
                context.drawImage(bitmap,0,0);
            } finally { context.restore(); }
            state.canvas.dataset.imageBackend = "webgpu";
        } finally { bitmap.close(); }
    } else {
        releaseGpu(state);
        const pixels = await run(width,height,() => context.getImageData(0,0,width,height).data.buffer);
        if (api.getState(id) !== state) throw Error('The image editor was closed.');
        context.putImageData(new ImageData(new Uint8ClampedArray(pixels.buffer, pixels.byteOffset, pixels.byteLength), width, height), 0, 0);
        state.canvas.dataset.imageBackend = "cpu";
    }
    state.layers?.refresh();
    invalidateExport(state);
    api.refreshPreview(state);
}

export async function exportManaged(id, useCrop) {
    const plan = api.prepareExport(id, useCrop);
    const { state, work, width, height, format, quality } = plan;
    if (work.width === width && work.height === height) return api.encodeNative(plan);
    const codec = ['image/png', 'image/jpeg', 'image/webp'].indexOf(format);
    if (codec < 0) throw Error('Unsupported export format.');
    const sourcePixels = work.width * work.height;
    // A single reducer benefits from fewer round trips. Split PNG into
    // smaller bands only when the encoder can overlap multiple reducers.
    const limit = sourcePixels < 4_000_000 ? 1 : sourcePixels >= 12_000_000 || codec === 2 ? 4 : 3;
    const available = Math.min(limit, Math.max(1, (navigator.hardwareConcurrency || 2) - 1));
    const parallelPng = codec === 0 && available >= 3;
    const budget = sourcePixels <= bandPixels ? bandPixels :
        codec === 0 ? (parallelPng ? 96 : 192) * 1024 : codec === 2 ? 224 * 1024 : bandPixels / 2;
    const rowsPerBand = Math.max(1, Math.min(height, Math.floor(budget / work.width * height / work.height)));
    // A JPEG strip ends on an MCU boundary, except for the final padded strip.
    const step = codec === 1 && rowsPerBand < height ? Math.floor(rowsPerBand / 8) * 8 : rowsPerBand;
    const bounded = step > 0 && canUseWorkers(sourcePixels, width, height, state.workers?.length);
    const count = bounded ? Math.min(available, Math.ceil(height / step)) : 0;
    const context = work.getContext('2d');
    const args = [width, height, codec, quality];
    const frame = processor => {
        const input = context.getImageData(0, 0, work.width, work.height);
        return processor.run('frame', [work.width, work.height, ...args], input.data.buffer);
    };
    try {
        const bytes = await processImage(state, count, async (workers, current) => {
            if (step === height) return frame(workers[0]);
            const prepare = [work.width, work.height, width, height, step, false];
            for (let pass = 0; pass <= 1; pass++) {
                // Worker zero encodes in order. Other workers can read and
                // reduce their next band while it consumes the preceding one.
                const dedicated = (codec !== 2 && workers.length >= 2) ||
                    (codec === 2 && workers.length >= 2 && (workers.length > 2 || pass === 1));
                const setup = await Promise.all(workers.map((worker, i) =>
                    worker.run('prepare', i ? prepare : [...prepare, codec, quality, pass === 1, dedicated])));
                const { start } = setup[0];
                const { ranges } = setup[dedicated ? 1 : 0];
                const reduce = (worker, first) => {
                    const index = first / step * 2;
                    const input = context.getImageData(0, ranges[index], work.width, ranges[index + 1]);
                    const task = worker.run('reduce', [first, Math.min(step, height - first)], input.data.buffer, dedicated && workers.length >= 3);
                    // A failed earlier band can abandon outstanding work.
                    task.catch(() => {});
                    return task;
                };
                // Keep one band in flight per reducer. Hand completed
                // bands to the encoder in order, even if they finish early.
                const reducers = dedicated ? workers.slice(1) : workers;
                const distance = step * reducers.length;
                const pending = reducers.map((worker, i) =>
                    start + i * step < height ? reduce(worker, start + i * step) : null);
                let writing;
                for (let first = start, index = 0; first < height; first += step, index++) {
                    current();
                    const i = index % reducers.length;
                    const own = reducers[i] === workers[0];
                    if (own && index) pending[i] = reduce(reducers[i], first);
                    const band = await pending[i];
                    current();
                    if (own) continue;
                    if (first + distance < height) pending[i] = reduce(reducers[i], first + distance);
                    const rows = Math.min(step, height - first);
                    if (band.length !== rows * width * 4) throw Error('Incomplete output band.');
                    if (writing) {
                        await writing;
                        current();
                    }
                    const task = workers[0].run('append', [first, rows], band.buffer);
                    if (dedicated) {
                        // A failed resize may cause an early exit before the next await.
                        writing = task;
                        writing.catch(() => {});
                    } else await task;
                }
                if (writing) await writing;
                current();
                const file = await workers[0].run('encode', []);
                if (file !== true) return file;
                // Replay uncached VP8L rows or a changed PNG representation.
                // Neither encoder has to retain the reduced frame.
                current();
            }
            throw Error('Image replay failed.');
        }, processor => {
            if (sourcePixels <= bandPixels) return frame(processor);
            if (bounded) return processor.run('localBands', [work.width, work.height, width, height, step, codec, quality], null, context);
            return processor.run('localExport', [work.width, work.height, ...args], null, context);
        });
        // These private snapshots are independent of worker and canvas
        // storage. Keep them intact until the caller requests a stream.
        const parts = Array.isArray(bytes) ? bytes : [bytes];
        const size = parts.reduce((n, part) => n + part.byteLength, 0);
        return api.finish(plan, { parts, size });
    } finally {
        work.width = 0;
    }
}

// Managed exports can fill the caller's final array synchronously. A
// borrowed memory view must never survive an await or another Wasm call.
export function resultLength(id) {
    const result = api.getResultStream(id);
    return result.parts ? result.size : 0;
}

function copyParts(result, destination) {
    if (destination.byteLength !== result.size) throw Error('Image size changed.');
    let offset = 0;
    for (const part of result.parts) {
        destination.set(part, offset);
        offset += part.byteLength;
    }
}

export function copyResult(id, destination) {
    copyParts(api.getResultStream(id), destination);
}

export async function getResult(id) {
    const result = api.getResultStream(id);
    if (!result.parts) return new Uint8Array(await result.arrayBuffer());
    const bytes = new Uint8Array(result.size);
    copyParts(result, bytes);
    return bytes;
}

export async function preloadPhoton() {
    await initPhoton();
}

export function dispose(id) {
    api.dispose(id);
}
