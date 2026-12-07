// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
//
// <dnet-virtualize>: the browser side of DnetVirtualize<TItem>, a port of ASP.NET Core 11.0.0's Virtualize.ts
// (src/Components/Web.JS/src/Virtualize.ts) to a renderer-independent custom element (ADR-0016). The observers, measurements,
// anchoring, convergence and alignment are Virtualize.ts's; what differs is the interop:
//
//  * The element is the component's root (display: contents): the first and last element children are the spacers, and the
//    rows are the elements between them, as Virtualize renders them inside its parent.
//  * C# calls the element's methods (Element.Call, string arguments) instead of Blazor._internal.Virtualize.*; each call runs in
//    a microtask, so the DOM updates of the same flush are applied first.
//  * The element reports with a bubbling change event whose target .value is the message, instead of invokeMethodAsync:
//      ready                                  the element is connected (C# then calls init)
//      spacer|before|size|separation|container|reason, spacer|after|…   OnSpacerBeforeVisible / OnSpacerAfterVisible
//      rendered|seq                           a refresh call has been applied (OnAfterRenderAsync's JS part is done)
//      aligned|seq|direction                  alignToItem's result ('' for null)
//      following|seq|top|bottom               isFollowingTop / isFollowingBottom (1 or 0)
//  * The layout attributes are data-dnet-virtualize-reserved-height and data-dnet-virtualize-loop-breaker-transform.
(() => {
  if (customElements.get('dnet-virtualize')) {
    return;
  }

  const THROTTLE_MS = 50;
  const SpacerVisibilityReason = {
    UserScroll: 0,
    ProgrammaticScroll: 1,
    ViewportFill: 2,
    RenderedContentMeasurement: 3,
  };

  const ViewportFillDirection = {
    Covered: 0,
    Before: 1,
    After: 2,
  };

  const ScrollSource = {
    None: 0,
    UserScroll: 1,
    AlignToItem: 2,
    RestoreSnapshot: 3,
  };

  function findClosestScrollContainer(element) {
    // If we recurse up as far as body or the document root, return null so that the
    // IntersectionObserver observes intersection with the top-level scroll viewport
    // instead of the with body/documentElement which can be arbitrarily tall.
    if (!element || element === document.body || element === document.documentElement) {
      return null;
    }

    const style = getComputedStyle(element);

    if (style.overflowY !== 'visible' && style.overflowY !== 'hidden' && style.overflowY !== 'clip') {
      return element;
    }

    return findClosestScrollContainer(element.parentElement);
  }

  function getScaleFactor(spacerBefore, spacerAfter) {
    const el = spacerBefore.offsetHeight > 0 ? spacerBefore
      : spacerAfter.offsetHeight > 0 ? spacerAfter
        : null;
    if (!el) {
      return 1;
    }
    const scale = el.getBoundingClientRect().height / el.offsetHeight;
    return (Number.isFinite(scale) && scale > 0) ? scale : 1;
  }

  function isValidTableElement(element) {
    if (element === null) {
      return false;
    }

    return ((element instanceof HTMLTableElement && element.style.display === '') || element.style.display === 'table')
      || ((element instanceof HTMLTableSectionElement && element.style.display === '') || element.style.display === 'table-row-group');
  }

  // Virtualize.ts's init, with the element as the dotNetHelper: returns the entry Virtualize keeps per component.
  function init(host, spacerBefore, spacerAfter, anchorMode = 1, rootMargin = 50) {
    const post = (message) => host.post(message);
    const scrollContainer = findClosestScrollContainer(spacerBefore);
    const scrollElement = scrollContainer || document.documentElement;
    // The spacers' parent is this element (display: contents); the table check looks at the element the rows lay out in.
    const isTable = isValidTableElement(host.parentElement);

    // Ensure the scroll container is focusable for Home/End key handling.
    // Use tabindex="-1" so it's focusable via click/JS but not added to the tab order.
    if (scrollContainer && !scrollContainer.hasAttribute('tabindex')) {
      scrollContainer.setAttribute('tabindex', '-1');
    }
    const supportsAnchor = CSS.supports('overflow-anchor', 'auto');
    const useNativeAnchoring = !isTable && supportsAnchor;

    const rangeBetweenSpacers = document.createRange();

    if (isTable) {
      spacerBefore.style.display = 'table-row';
      spacerAfter.style.display = 'table-row';
    }

    // Applies one-time base style (flex-shrink) on first sight of an element.
    const baseStylesAppliedProp = Symbol();
    function ensureBaseStyles(el) {
      if (el[baseStylesAppliedProp]) {
        return;
      }
      el[baseStylesAppliedProp] = true;
      el.style.flexShrink = '0';
    }

    const layoutAttrs = [
      ['data-dnet-virtualize-reserved-height', 'height', (n) => `${n}px`],
      ['data-dnet-virtualize-loop-breaker-transform', 'transform', (n) => `translateY(${n}px)`],
    ];
    const layoutAttrNames = layoutAttrs.map(([a]) => a);
    function applyLayoutAttrs(el) {
      ensureBaseStyles(el);
      for (const [attr, styleProp, format] of layoutAttrs) {
        const raw = el.getAttribute(attr);
        const n = raw ? Number(raw) : NaN;
        if (Number.isFinite(n)) {
          el.style.setProperty(styleProp, format(n));
        } else {
          el.style.removeProperty(styleProp);
        }
      }
    }

    // Apply layout attributes before the MutationObserver starts catching changes.
    function applyLayoutAttrsBetweenSpacers() {
      for (let el = spacerBefore;
        el && el !== spacerAfter.nextElementSibling;
        el = el.nextElementSibling) {
        if (layoutAttrNames.some(a => el.hasAttribute(a))) {
          applyLayoutAttrs(el);
        }
      }
    }
    applyLayoutAttrsBetweenSpacers();

    if (useNativeAnchoring) {
      // Prevent spacers from being used as scroll anchors — only rendered items should anchor.
      spacerBefore.style.overflowAnchor = 'none';
      spacerAfter.style.overflowAnchor = 'none';
    } else {
      // Manual compensation path for tables and browsers without native anchoring.
      scrollElement.style.overflowAnchor = 'none';
    }

    let restoreAnchorOnMutation = false;
    // Observe only the two spacers. Placeholders are siblings between them, so on each spacer mutation we walk the
    // sibling chain to reapply styles.
    const mutationObserver = new MutationObserver(() => {
      applyLayoutAttrsBetweenSpacers();
      if (restoreAnchorOnMutation) {
        restoreAnchorOnMutation = false;
        restoreAnchorForShift();
      }
    });

    function flushPendingStyleMutations() {
      if (mutationObserver.takeRecords().length > 0) {
        applyLayoutAttrsBetweenSpacers();
      }
    }
    const spacerObserverOptions = {
      attributes: true,
      attributeFilter: layoutAttrNames,
    };
    mutationObserver.observe(spacerBefore, spacerObserverOptions);
    mutationObserver.observe(spacerAfter, spacerObserverOptions);

    const intersectionObserver = new IntersectionObserver(intersectionCallback, {
      root: scrollContainer,
      rootMargin: `${rootMargin}px`,
    });

    intersectionObserver.observe(spacerBefore);
    intersectionObserver.observe(spacerAfter);

    const convergence = {
      top: false,
      bottom: false,
      items: new Set(),
      isConverging() {
        return this.top || this.bottom;
      },
    };

    const nativeAnchoring = {
      suspendedFor: new Set(),
      suspend(reason) {
        this.suspendedFor.add(reason);
        if (useNativeAnchoring) {
          scrollElement.style.overflowAnchor = 'none';
        }
      },
      resume(reason) {
        if (!this.suspendedFor.delete(reason)) {
          return;
        }
        if (useNativeAnchoring && this.suspendedFor.size === 0) {
          scrollElement.style.overflowAnchor = '';
        }
      },
    };

    const anchoredItems = new Map();
    let scrollTriggeredRender = false;

    const scrollActivity = {
      source: ScrollSource.None,
      _ignoreNextScroll: false,
      ignoreNextScroll() {
        this._ignoreNextScroll = true;
      },
      consumeIgnoreScroll() {
        if (!this._ignoreNextScroll) {
          return false;
        }
        this._ignoreNextScroll = false;
        return true;
      },
      consumeScroll() {
        this.source = ScrollSource.None;
      },
      clear() {
        this.consumeScroll();
        reobserveSpacers();
      },
    };
    const isViewportAtBottom = () =>
      scrollElement.scrollHeight <= scrollElement.clientHeight
      || Math.abs(scrollElement.scrollTop + scrollElement.clientHeight - scrollElement.scrollHeight) < 2;
    const bottomTracking = {
      // Was the viewport at the bottom as of the last render? Drives the append re-pin.
      wasAtBottomLastRender: false,
      // Has the viewport actually reached the bottom? Not set at mount, stays sticky across appends.
      reached: false,
      // Follow intent: true in End mode (or after a user-initiated End-key jump) until the user scrolls away.
      following: (anchorMode & 2) !== 0,
    };
    const topTracking = {
      following: (anchorMode & 1) !== 0,
    };
    const clearTopFollow = () => {
      topTracking.following = false;
    };
    const clearBottomFollow = () => {
      bottomTracking.following = false;
      bottomTracking.reached = false;
      bottomTracking.wasAtBottomLastRender = false;
    };
    const anchorModeIs = {
      get none() { return anchorMode === 0; },
      get beginning() { return (anchorMode & 1) !== 0; },
      get end() { return (anchorMode & 2) !== 0; },
    };
    const isAtScrollTop = () => scrollElement.scrollTop < 1;
    // Pending scroll correction after redistribution changes spacer→item heights.
    let pendingScrollCorrection = false;
    let scrollCorrectionItemIndex = 0;
    let scrollCorrectionOffset = 0;

    function reobserveSpacers() {
      intersectionObserver.unobserve(spacerBefore);
      intersectionObserver.observe(spacerBefore);
      intersectionObserver.unobserve(spacerAfter);
      intersectionObserver.observe(spacerAfter);
    }

    // Called by C# at the start of a programmatic ScrollToItem, before the align scroll itself.
    function beginProgrammaticScroll() {
      stopConvergenceObserving();
      clearTopFollow();
      clearBottomFollow();
      scrollActivity.source = ScrollSource.AlignToItem;
      pendingCallbacks.delete(spacerBefore);
      pendingCallbacks.delete(spacerAfter);
    }

    function getObservedHeight(entry) {
      return entry.borderBoxSize?.[0]?.blockSize ?? entry.contentRect.height;
    }

    function compensateScrollForItemResizes(entries) {
      let scrollDelta = 0;
      const containerTop = scrollContainer
        ? scrollContainer.getBoundingClientRect().top
        : 0;

      for (const entry of entries) {
        if (entry.target === spacerBefore || entry.target === spacerAfter) {
          continue;
        }

        if (entry.target.isConnected) {
          const el = entry.target;
          const oldHeight = anchoredItems.get(el);
          const newHeight = getObservedHeight(entry);
          anchoredItems.set(el, newHeight);

          if (oldHeight !== undefined && oldHeight !== newHeight) {
            if (el.getBoundingClientRect().top < containerTop) {
              scrollDelta += (newHeight - oldHeight);
            }
          }
        }
      }

      if (scrollDelta !== 0 && scrollElement.scrollTop > 0) {
        scrollElement.scrollTop += scrollDelta;
      }
    }

    // ResizeObserver roles:
    //  1. Always observes both spacers so that when a spacer resizes we re-trigger the IntersectionObserver.
    //  2. For convergence (sticky-top/bottom) - observes elements for geometry changes, drives the scroll position.
    //  3. Manual scroll compensation (tables/Safari) — adjusts scrollTop when above-viewport items resize.
    const resizeObserver = new ResizeObserver((entries) => {
      if (convergence.isConverging()) {
        scrollElement.scrollTop = convergence.bottom ? scrollElement.scrollHeight : 0;
        const spacer = convergence.bottom ? spacerAfter : spacerBefore;
        if (spacer.offsetHeight === 0) {
          stopConvergenceObserving();
        }
      }

      let spacerResized = false;
      for (const entry of entries) {
        if (entry.target === spacerBefore || entry.target === spacerAfter) {
          spacerResized = true;
          const spacer = entry.target;
          if (spacer.isConnected) {
            intersectionObserver.unobserve(spacer);
            intersectionObserver.observe(spacer);
          }
        }
      }

      // Manual scroll compensation: adjust scrollTop for above-viewport resizes.
      if (!useNativeAnchoring) {
        compensateScrollForItemResizes(entries);
        return;
      }

      if (spacerResized) {
        nativeAnchoring.resume('slide');
      }
    });

    // Always observe both spacers for the IntersectionObserver re-trigger.
    resizeObserver.observe(spacerBefore);
    resizeObserver.observe(spacerAfter);

    function refreshObservedElements(isLoading) {
      // Ensure spacers are always observed (idempotent).
      resizeObserver.observe(spacerBefore);
      resizeObserver.observe(spacerAfter);

      // During convergence, keep the observed element set in sync with the DOM
      // and force scroll position to prevent bounce-back between renders.
      if (convergence.isConverging()) {
        if (convergence.bottom) {
          scrollElement.scrollTop = scrollElement.scrollHeight;
        } else if (convergence.top) {
          scrollElement.scrollTop = 0;
        }

        const currentItems = new Set();
        for (let el = spacerBefore.nextElementSibling; el && el !== spacerAfter; el = el.nextElementSibling) {
          resizeObserver.observe(el);
          currentItems.add(el);
        }
        // Unobserve items removed during re-render.
        for (const el of convergence.items) {
          if (!currentItems.has(el)) {
            resizeObserver.unobserve(el);
          }
        }
        convergence.items = currentItems;
        return;
      }

      // Manual compensation: observe items so ResizeObserver can compensate scrollTop.
      if (!useNativeAnchoring && !scrollTriggeredRender) {
        const currentItems = new Set();
        for (let el = spacerBefore.nextElementSibling; el && el !== spacerAfter; el = el.nextElementSibling) {
          resizeObserver.observe(el);
          currentItems.add(el);
        }

        for (const [el] of anchoredItems) {
          if (!currentItems.has(el)) {
            resizeObserver.unobserve(el);
            anchoredItems.delete(el);
          }
        }
      }
      const wasScrollTriggered = scrollTriggeredRender;
      scrollTriggeredRender = false;

      if (!wasScrollTriggered || isLoading) {
        nativeAnchoring.resume('slide');
      }

      // End mode: pin new items into view if we're at the bottom now, or were and are still following.
      if (bottomTracking.following
        || (anchorModeIs.end && (bottomTracking.wasAtBottomLastRender || bottomTracking.reached))) {
        flushPendingStyleMutations();
        scrollElement.scrollTop = scrollElement.scrollHeight;
        scrollActivity.ignoreNextScroll();
        // Start convergence only when there are more items to load (spacerAfter > 0).
        if (!convergence.bottom && !convergence.top && spacerAfter.offsetHeight > 0) {
          scrollActivity.clear();
          startConvergenceObserving('bottom');
        }
      }

      // Correct drift from spacer→item height differences after redistribution.
      if (pendingScrollCorrection) {
        let el = spacerBefore.nextElementSibling;
        for (let i = 0; i < scrollCorrectionItemIndex && el && el !== spacerAfter; i++) {
          el = el.nextElementSibling;
        }
        if (el && el !== spacerAfter) {
          pendingScrollCorrection = false;
          const containerTop = scrollContainer ? scrollContainer.getBoundingClientRect().top : 0;
          const delta = (el.getBoundingClientRect().top - containerTop) - scrollCorrectionOffset;
          if (Math.abs(delta) > 1) {
            scrollElement.scrollTop += delta;
            scrollActivity.ignoreNextScroll();
          }
        }
      }

      // Capture the first visible item's position after each render.
      updateAnchorSnapshot();
    }

    // Corrects scrollTop after a render that shifted content, using the snapshot
    // saved by updateAnchorSnapshot() during the previous render cycle.
    function restoreAnchorForShift() {
      // Apply styles before we read layout
      flushPendingStyleMutations();

      const snapshot = entry.anchorSnapshot;
      if (!snapshot) {
        return;
      }
      entry.anchorSnapshot = null;

      if (convergence.isConverging()) {
        return;
      }

      // Retry a pending programmatic alignment now that items may be in DOM.
      if (pendingAlignLocalIndex !== null) {
        const pending = pendingAlignLocalIndex;
        pendingAlignLocalIndex = null;
        alignToItemAt(pending);
        return;
      }

      // Beginning mode at the very top: show new items by converging to top.
      if (anchorModeIs.beginning && snapshot.scrollTop < 1) {
        scrollElement.scrollTop = 0;
        startConvergenceObserving('top');
        reobserveSpacers();
        return;
      }

      const newOffset = measureLocalChildOffset(snapshot.anchorItemIndex);
      if (Number.isNaN(newOffset)) {
        return;
      }
      const delta = newOffset - snapshot.anchorOffset;

      // Save anchor for drift correction.
      scrollActivity.source = ScrollSource.RestoreSnapshot;
      scrollActivity.ignoreNextScroll();
      if (Math.abs(delta) > 1) {
        scrollCorrectionItemIndex = snapshot.anchorItemIndex;
        pendingScrollCorrection = true;
      }

      // End mode: only carry the at-bottom state forward if the viewport is actually at the bottom right now.
      const preserveWasAtBottom = anchorModeIs.end && isViewportAtBottom();

      if (Math.abs(delta) > 1) {
        scrollElement.scrollTop += delta;
      }

      // Save anchor offset AFTER scrollTop adjustment for drift correction.
      if (pendingScrollCorrection) {
        const correctedOffset = measureLocalChildOffset(snapshot.anchorItemIndex);
        if (!Number.isNaN(correctedOffset)) {
          scrollCorrectionOffset = correctedOffset;
        }
      }

      if (preserveWasAtBottom) {
        bottomTracking.wasAtBottomLastRender = true;
      }
    }

    function startConvergenceObserving(direction) {
      const alreadyConverging = convergence.isConverging();
      convergence[direction] = true;
      if (alreadyConverging) return;
      nativeAnchoring.suspend('convergence');
      for (let el = spacerBefore.nextElementSibling; el && el !== spacerAfter; el = el.nextElementSibling) {
        resizeObserver.observe(el);
        convergence.items.add(el);
      }
    }

    function stopConvergenceObserving() {
      if (!convergence.isConverging()) return;
      convergence.top = false;
      convergence.bottom = false;
      for (const el of convergence.items) {
        resizeObserver.unobserve(el);
      }
      convergence.items.clear();
      nativeAnchoring.resume('convergence');
      anchoredItems.clear();
      // Take a fresh snapshot so the next anchor restore has valid data.
      updateAnchorSnapshot();
    }

    let pendingJumpToEnd = false;
    let pendingJumpToStart = false;

    function handleUserScrollInput() {
      const selfScrollInProgress = scrollActivity.source === ScrollSource.AlignToItem
        || scrollActivity.source === ScrollSource.RestoreSnapshot;
      scrollActivity.consumeIgnoreScroll();
      scrollActivity.source = ScrollSource.UserScroll;
      if (selfScrollInProgress) {
        reobserveSpacers();
      }
    }

    function handleUserPointerMove(e) {
      if (e.buttons !== 0) {
        handleUserScrollInput();
      }
    }

    function isUserScrollKey(key) {
      return ['ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', ' '].includes(key);
    }

    const keydownTarget = scrollContainer || document;
    function handleJumpKeys(ke) {
      if (ke.key === 'End') {
        scrollActivity.source = ScrollSource.UserScroll;
        reobserveSpacers();
        clearTopFollow();
        pendingJumpToEnd = true;
        pendingJumpToStart = false;
        if (!anchorModeIs.end) {
          bottomTracking.following = true;
          bottomTracking.reached = true;
        }
        if (!convergence.bottom && spacerAfter.offsetHeight > 0) {
          startConvergenceObserving('bottom');
        }
      } else if (ke.key === 'Home') {
        scrollActivity.source = ScrollSource.UserScroll;
        reobserveSpacers();
        topTracking.following = true;
        pendingJumpToStart = true;
        pendingJumpToEnd = false;
        clearBottomFollow();
        if (!convergence.top && spacerBefore.offsetHeight > 0) {
          startConvergenceObserving('top');
        }
      } else if (isUserScrollKey(ke.key)) {
        handleUserScrollInput();
      }
    }

    const scrollEventTarget = scrollContainer ?? window;
    function subscribeToUserScroll() {
      keydownTarget.addEventListener('keydown', handleJumpKeys);
      scrollEventTarget.addEventListener('wheel', handleUserScrollInput, { passive: true });
      scrollEventTarget.addEventListener('touchmove', handleUserScrollInput, { passive: true });
      scrollEventTarget.addEventListener('pointermove', handleUserPointerMove, { passive: true });
    }

    function unsubscribeFromUserScroll() {
      keydownTarget.removeEventListener('keydown', handleJumpKeys);
      scrollEventTarget.removeEventListener('wheel', handleUserScrollInput);
      scrollEventTarget.removeEventListener('touchmove', handleUserScrollInput);
      scrollEventTarget.removeEventListener('pointermove', handleUserPointerMove);
    }

    function subscribeToScroll() {
      scrollEventTarget.addEventListener('scroll', handleScroll, { passive: true });
    }

    function unsubscribeFromScroll() {
      scrollEventTarget.removeEventListener('scroll', handleScroll);
    }

    function handleScroll() {
      if (convergence.isConverging() || scrollActivity.consumeIgnoreScroll()) {
        return;
      }

      const selfScrollInProgress = scrollActivity.source === ScrollSource.AlignToItem
        || scrollActivity.source === ScrollSource.RestoreSnapshot;
      if (selfScrollInProgress) {
        return;
      }
      scrollActivity.source = ScrollSource.UserScroll;

      // A user scroll is the only thing that (re)sets follow state (self-scrolls early-return above).
      if (anchorModeIs.beginning || topTracking.following) {
        topTracking.following = isAtScrollTop();
      }
      if (anchorModeIs.end || bottomTracking.following) {
        const atBottom = isViewportAtBottom();
        bottomTracking.following = atBottom;
        bottomTracking.reached = atBottom;
      }

      updateAnchorSnapshot();
    }

    subscribeToUserScroll();
    subscribeToScroll();

    let pendingCallbacks = new Map();
    let callbackTimeout = null;
    let pendingAlignLocalIndex = null;

    // Walks `localIndex` siblings forward from spacerBefore to find the rendered child, returning its viewport-relative top
    // measured against the scroll container (or 0 for the window-scroll case). NaN when the slot is missing.
    function measureLocalChildOffset(localIndex) {
      let el = spacerBefore.nextElementSibling;
      for (let i = 0; i < localIndex && el && el !== spacerAfter; i++) {
        el = el.nextElementSibling;
      }
      if (!el || el === spacerAfter) {
        return Number.NaN;
      }
      const containerTop = scrollElement === document.documentElement
        ? 0
        : scrollElement.getBoundingClientRect().top;
      return el.getBoundingClientRect().top - containerTop;
    }

    function reportRenderedContentMeasurement() {
      const scaleFactor = getScaleFactor(spacerBefore, spacerAfter);
      rangeBetweenSpacers.setStartAfter(spacerBefore);
      rangeBetweenSpacers.setEndBefore(spacerAfter);
      const spacerSeparation = rangeBetweenSpacers.getBoundingClientRect().height / scaleFactor;
      const containerSize = scrollElement.getBoundingClientRect().height / scaleFactor;
      post(`spacer|before|0|${spacerSeparation}|${containerSize}|${SpacerVisibilityReason.RenderedContentMeasurement}`);
    }

    // Measures the target's viewport-relative top and aligns it to containerTop.
    function alignToItemAt(localIndex) {
      function beginAlign() {
        scrollActivity.ignoreNextScroll();
        scrollActivity.source = ScrollSource.AlignToItem;
        entry.anchorSnapshot = null;
        stopConvergenceObserving();
      }

      // Target row should be measured against the committed window, not a stale spacer height.
      flushPendingStyleMutations();
      const delta = measureLocalChildOffset(localIndex);
      if (Number.isNaN(delta)) {
        // Target item isn't in the committed window.
        pendingAlignLocalIndex = localIndex;
        beginAlign();
        return null;
      }
      pendingAlignLocalIndex = null;

      reportRenderedContentMeasurement();

      if (Math.abs(delta) > 0.5) {
        beginAlign();
        pendingJumpToStart = false;
        pendingJumpToEnd = false;
        scrollElement.scrollTo({ top: scrollElement.scrollTop + delta, behavior: 'instant' });
      }

      return getViewportFillDirection();
    }

    function getViewportBounds(scaleFactor) {
      let viewportTop = 0;
      let viewportBottom = document.documentElement.clientHeight;
      if (scrollContainer) {
        const scrollContainerRect = scrollContainer.getBoundingClientRect();
        viewportTop = scrollContainerRect.top + scrollContainer.clientTop * scaleFactor;
        viewportBottom = viewportTop + scrollContainer.clientHeight * scaleFactor;
      }
      return { top: viewportTop, bottom: viewportBottom };
    }

    function occupiesViewport(spacer, viewport) {
      const spacerRect = spacer.getBoundingClientRect();
      return Math.min(spacerRect.bottom, viewport.bottom) > Math.max(spacerRect.top, viewport.top);
    }

    function getViewportFillDirection() {
      const scaleFactor = getScaleFactor(spacerBefore, spacerAfter);
      const viewport = getViewportBounds(scaleFactor);
      if (occupiesViewport(spacerBefore, viewport)) {
        return ViewportFillDirection.Before;
      }
      if (occupiesViewport(spacerAfter, viewport)) {
        return ViewportFillDirection.After;
      }
      return ViewportFillDirection.Covered;
    }

    const entry = {
      refreshObservedElements,
      scrollElement,
      startConvergenceObserving,
      isFollowingTop: () => topTracking.following,
      isFollowingBottom: () => bottomTracking.following,
      setAnchorMode: (mode) => {
        anchorMode = mode;
        topTracking.following = (mode & 1) !== 0 && isAtScrollTop();
        bottomTracking.following = (mode & 2) !== 0;
        bottomTracking.reached = isViewportAtBottom();
      },
      restoreAnchor: (onNextMutation) => {
        if (onNextMutation) {
          if (!useNativeAnchoring) {
            updateAnchorSnapshot();
            restoreAnchorOnMutation = true;
          }
          return;
        }
        restoreAnchorOnMutation = false;
        restoreAnchorForShift();
      },
      alignToItem: alignToItemAt,
      beginProgrammaticScroll,
      anchorSnapshot: null,
      dispose: () => {
        intersectionObserver.disconnect();
        mutationObserver.disconnect();
        stopConvergenceObserving();
        anchoredItems.clear();
        resizeObserver.disconnect();
        unsubscribeFromUserScroll();
        unsubscribeFromScroll();
        if (callbackTimeout) {
          clearTimeout(callbackTimeout);
          callbackTimeout = null;
        }
        pendingCallbacks.clear();
      },
    };

    function flushPendingCallbacks() {
      if (pendingCallbacks.size === 0) return;
      const entries = Array.from(pendingCallbacks.values());
      pendingCallbacks.clear();
      processIntersectionEntries(entries);
    }

    function intersectionCallback(entries) {
      entries.forEach(e => pendingCallbacks.set(e.target, e));

      if (!callbackTimeout) {
        flushPendingCallbacks();

        callbackTimeout = setTimeout(() => {
          callbackTimeout = null;
          flushPendingCallbacks();
        }, THROTTLE_MS);
      }
    }

    function updateBottomConvergence(userScrolled) {
      if (spacerAfter.offsetHeight === 0) {
        if (convergence.bottom) {
          stopConvergenceObserving();
        }
        return;
      }
      if (convergence.bottom) return;

      // pendingJumpToEnd is user-initiated (End key) — always honor it.
      if (pendingJumpToEnd) {
        startConvergenceObserving('bottom');
        scrollElement.scrollTop = scrollElement.scrollHeight;
        pendingJumpToEnd = false;
        return;
      }

      if (!anchorModeIs.end && !userScrolled) return;

      const atBottom = scrollElement.scrollTop + scrollElement.clientHeight >= scrollElement.scrollHeight - 1;
      if (!atBottom) return;

      startConvergenceObserving('bottom');
    }

    function updateTopConvergence() {
      if (spacerBefore.offsetHeight === 0) {
        if (convergence.top) {
          stopConvergenceObserving();
        }
        return;
      }
      if (convergence.top) return;

      // pendingJumpToStart is user-initiated (Home key) — always honor it.
      if (pendingJumpToStart) {
        startConvergenceObserving('top');
        scrollElement.scrollTop = 0;
        pendingJumpToStart = false;
        return;
      }

      if (!anchorModeIs.beginning) return;

      const atTop = isAtScrollTop();
      if (!atTop) return;

      startConvergenceObserving('top');
    }

    // Saves the first visible item's child index and viewport-relative position.
    function updateAnchorSnapshot() {
      bottomTracking.wasAtBottomLastRender = isViewportAtBottom();

      const containerTop = scrollContainer
        ? scrollContainer.getBoundingClientRect().top
        : 0;

      let anchorItemIndex = 0;
      for (let el = spacerBefore.nextElementSibling;
        el && el !== spacerAfter;
        el = el.nextElementSibling) {
        const rect = el.getBoundingClientRect();
        if (rect.bottom > containerTop) {
          const existing = entry.anchorSnapshot;
          const nativeAnchoringUnavailable = !useNativeAnchoring || (scrollContainer !== null && isAtScrollTop());
          // Keep the pre-shift snapshot for None/End modes, and for Start modes that are not actively converging to the top.
          const modePinsTopItem = !anchorModeIs.beginning || !convergence.top;
          const itemAlreadyShifted = rect.top - containerTop > rect.height;
          if (nativeAnchoringUnavailable && modePinsTopItem && existing && itemAlreadyShifted) {
            return;
          }
          entry.anchorSnapshot = {
            anchorItemIndex,
            anchorOffset: rect.top - containerTop,
            scrollTop: scrollElement.scrollTop,
          };
          return;
        }
        anchorItemIndex++;
      }
      entry.anchorSnapshot = null;
    }

    function processIntersectionEntries(entries) {
      // Check if the spacers are still in the DOM. They may have been removed if the component was disposed.
      if (!spacerBefore.isConnected || !spacerAfter.isConnected) {
        return;
      }

      const source = scrollActivity.source;
      if (source === ScrollSource.UserScroll) {
        // An ongoing scroll re-arms UserScroll every tick (handleUserScroll). Consuming prevents stale activity status.
        scrollActivity.consumeScroll();
      }

      // Keep the anchor snapshot fresh on every IO callback. Skip while a self-scroll is settling.
      const isSelfScroll = source === ScrollSource.AlignToItem || source === ScrollSource.RestoreSnapshot;
      if (!isSelfScroll) {
        updateAnchorSnapshot();
      }

      const bothSpacersIntersect = entries.some(e => e.target === spacerBefore && e.isIntersecting)
        && entries.some(e => e.target === spacerAfter && e.isIntersecting);

      const intersectingEntries = entries.filter(e => {
        if (bothSpacersIntersect && e.target === spacerAfter) {
          // When both spacers are visible, report only the before spacer to avoid conflicting callbacks.
          return false;
        }

        if (e.isIntersecting) {
          if (!isSelfScroll) {
            // Convergence to the top/bottom edge should not fight with self scroll.
            if (e.target === spacerAfter) {
              updateBottomConvergence(source === ScrollSource.UserScroll);
            } else if (e.target === spacerBefore) {
              updateTopConvergence();
            }
          }
          return true;
        }
        if (e.target === spacerAfter && convergence.bottom && spacerAfter.offsetHeight > 0) {
          scrollElement.scrollTop = scrollElement.scrollHeight;
        } else if (e.target === spacerBefore && convergence.top && spacerBefore.offsetHeight > 0) {
          scrollElement.scrollTop = 0;
        }
        return false;
      });

      if (intersectingEntries.length === 0) {
        if (source === ScrollSource.AlignToItem) {
          scrollActivity.clear();
        }
        return;
      }

      const scaleFactor = getScaleFactor(spacerBefore, spacerAfter);

      rangeBetweenSpacers.setStartAfter(spacerBefore);
      rangeBetweenSpacers.setEndBefore(spacerAfter);
      const spacerSeparation = rangeBetweenSpacers.getBoundingClientRect().height / scaleFactor;

      intersectingEntries.forEach((e) => {
        const containerSize = (e.rootBounds?.height ?? 0) / scaleFactor;
        const reason = source === ScrollSource.UserScroll
          ? SpacerVisibilityReason.UserScroll
          : (isSelfScroll && (e.target === spacerBefore || source === ScrollSource.RestoreSnapshot))
            ? SpacerVisibilityReason.ProgrammaticScroll
            : SpacerVisibilityReason.ViewportFill;

        const isBefore = e.target === spacerBefore;
        const spacer = isBefore ? spacerBefore : spacerAfter;

        if (!isBefore && spacer.offsetHeight === 0) {
          return;
        }

        // ProgrammaticScroll callbacks are ignored by C#, so no item redistribution and no re-render happens.
        if (reason !== SpacerVisibilityReason.ProgrammaticScroll) {
          scrollTriggeredRender = true;
          if (spacer.offsetHeight > 0) {
            nativeAnchoring.suspend('slide');
          }
        }

        const spacerSize = isBefore
          ? (e.intersectionRect.top - e.boundingClientRect.top) / scaleFactor
          : (e.boundingClientRect.bottom - e.intersectionRect.bottom) / scaleFactor;
        post(`spacer|${isBefore ? 'before' : 'after'}|${spacerSize}|${spacerSeparation}|${containerSize}|${reason}`);
      });

      if (source === ScrollSource.AlignToItem) {
        scrollActivity.clear();
      }
    }

    return entry;
  }

  class DnetVirtualizeElement extends HTMLElement {
    connectedCallback() {
      if (this._announced) {
        return;
      }
      this._announced = true;
      this.post('ready');
    }

    disconnectedCallback() {
      // NwUi.UI moves nodes only by removing them: a disconnected element belongs to a disposed component.
      queueMicrotask(() => {
        if (!this.isConnected && this._entry) {
          this._entry.dispose();
          this._entry = null;
        }
      });
    }

    // Events go out in a microtask: never while the renderer is applying DOM updates.
    post(message) {
      queueMicrotask(() => {
        if (!this.isConnected) {
          return;
        }
        this.value = message;
        this.dispatchEvent(new Event('change', { bubbles: true }));
      });
    }

    init(anchorMode) {
      queueMicrotask(() => {
        const spacerBefore = this.firstElementChild;
        const spacerAfter = this.lastElementChild;
        // If the component was disposed before the call ran, the spacers may be gone.
        if (this._entry || !spacerBefore || !spacerAfter || spacerBefore === spacerAfter || !this.isConnected) {
          return;
        }
        this._entry = init(this, spacerBefore, spacerAfter, Number(anchorMode));
      });
    }

    // OnAfterRenderAsync's JS calls, in Virtualize's order: scrollToBottom, setAnchorMode, restoreAnchor, refreshObservers.
    refresh(seq, isLoading, scrollToBottom, anchorMode, restoreAnchor) {
      queueMicrotask(() => {
        const entry = this._entry;
        if (entry) {
          if (scrollToBottom === '1' && entry.isFollowingBottom()) {
            entry.scrollElement.scrollTop = entry.scrollElement.scrollHeight;
            entry.startConvergenceObserving('bottom');
          }
          if (anchorMode !== '') {
            entry.setAnchorMode(Number(anchorMode));
          }
          if (restoreAnchor === '1') {
            entry.restoreAnchor(false);
          }
          entry.refreshObservedElements(isLoading === '1');
        }
        this.post(`rendered|${seq}`);
      });
    }

    restoreAnchor(onNextMutation) {
      queueMicrotask(() => this._entry?.restoreAnchor(onNextMutation === '1'));
    }

    beginProgrammaticScroll() {
      queueMicrotask(() => this._entry?.beginProgrammaticScroll());
    }

    align(seq, localIndex) {
      queueMicrotask(() => {
        const direction = this._entry ? this._entry.alignToItem(Number(localIndex)) : null;
        this.post(`aligned|${seq}|${direction ?? ''}`);
      });
    }

    following(seq) {
      queueMicrotask(() => {
        const entry = this._entry;
        this.post(`following|${seq}|${entry?.isFollowingTop() ? 1 : 0}|${entry?.isFollowingBottom() ? 1 : 0}`);
      });
    }
  }

  customElements.define('dnet-virtualize', DnetVirtualizeElement);
})();
