// Overlay behaviour that needs the page outside the app root, as light-DOM custom elements the
// DnetOverlay container renders (ADR-0008). The logic is Dnet.Blazor's dnet-overlay.js
// (activateFocusTrap / deactivateFocusTrap / setDocumentScrollBlocked), driven by element lifetime
// instead of interop calls.

function getFocusableElements(element) {
    return Array.prototype.slice.call(element.querySelectorAll(
        'a[href], area[href], input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), button:not([disabled]), iframe, object, embed, [contenteditable], [tabindex]:not([tabindex="-1"])'))
        .filter(function (candidate) {
            return !candidate.hasAttribute('hidden') && candidate.getClientRects().length > 0;
        });
}

// <dnet-focus-trap hidden data-target="pane id" data-initial-focus="selector" data-restore-focus="true">
// Keeps Tab inside the target, focuses it when connected and gives focus back when removed.
class DnetFocusTrap extends HTMLElement {
    connectedCallback() {
        var element = document.getElementById(this.dataset.target || '');
        if (!element) return;
        this.trapElement = element;
        this.previousFocus = document.activeElement;
        this.onKeyDown = function (event) {
            if (event.key !== 'Tab') return;
            var focusable = getFocusableElements(element);
            if (!focusable.length) {
                event.preventDefault();
                element.focus({ preventScroll: true });
                return;
            }
            var currentIndex = focusable.indexOf(document.activeElement);
            if (event.shiftKey && (currentIndex <= 0 || !element.contains(document.activeElement))) {
                event.preventDefault();
                focusable[focusable.length - 1].focus();
            } else if (!event.shiftKey && (currentIndex === -1 || currentIndex === focusable.length - 1)) {
                event.preventDefault();
                focusable[0].focus();
            } else {
                // The browser moves focus itself. Its tab order can skip elements this list counts (WebKit
                // does not tab to buttons by default), so Tab from the last text field would leave the
                // dialog; Dnet.Blazor's trap has that leak (blockers.md, B-11). Bring focus back if it left.
                var shift = event.shiftKey;
                var self = this;
                setTimeout(function () {
                    if (self.trapElement !== element || element.contains(document.activeElement)) return;
                    var candidates = getFocusableElements(element);
                    var target = shift ? candidates[candidates.length - 1] : candidates[0];
                    (target || element).focus({ preventScroll: true });
                }, 0);
            }
        }.bind(this);
        element.addEventListener('keydown', this.onKeyDown, true);
        var selector = this.dataset.initialFocus;
        var self = this;
        window.requestAnimationFrame(function () {
            if (!self.isConnected || !element.isConnected) return;
            var initialFocus = selector ? element.querySelector(selector) : null;
            var target = initialFocus || getFocusableElements(element)[0] || element;
            if (typeof target.focus === 'function') target.focus({ preventScroll: true });
        });
    }

    disconnectedCallback() {
        if (!this.trapElement) return;
        this.trapElement.removeEventListener('keydown', this.onKeyDown, true);
        this.trapElement = null;
        var previous = this.previousFocus;
        this.previousFocus = null;
        if (this.dataset.restoreFocus !== 'false' && previous && previous.isConnected && typeof previous.focus === 'function') {
            previous.focus({ preventScroll: true });
        }
    }
}

// <dnet-scroll-block hidden>: the document cannot scroll while one is connected.
var scrollBlocks = 0;
var scrollBlockState = null;

class DnetScrollBlock extends HTMLElement {
    connectedCallback() {
        if (scrollBlocks++ > 0) return;
        var documentElement = document.documentElement;
        var body = document.body;
        var scrollbarWidth = Math.max(0, window.innerWidth - documentElement.clientWidth);
        scrollBlockState = {
            documentElementOverflow: documentElement.style.overflow,
            bodyOverflow: body.style.overflow,
            bodyPaddingRight: body.style.paddingRight
        };
        documentElement.style.overflow = 'hidden';
        body.style.overflow = 'hidden';
        if (scrollbarWidth) body.style.paddingRight = scrollbarWidth + 'px';
    }

    disconnectedCallback() {
        if (--scrollBlocks > 0 || !scrollBlockState) return;
        document.documentElement.style.overflow = scrollBlockState.documentElementOverflow;
        document.body.style.overflow = scrollBlockState.bodyOverflow;
        document.body.style.paddingRight = scrollBlockState.bodyPaddingRight;
        scrollBlockState = null;
    }
}

if (!customElements.get('dnet-focus-trap')) customElements.define('dnet-focus-trap', DnetFocusTrap);
if (!customElements.get('dnet-scroll-block')) customElements.define('dnet-scroll-block', DnetScrollBlock);
