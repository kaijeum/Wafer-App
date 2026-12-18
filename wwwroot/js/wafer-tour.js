// Wayf onboarding tour: spotlight + tooltip bubble hosted by the Wayf mascot.
// Completion is stored in localStorage, keyed per user ID (no DB / EF migration needed).
(function (global) {
    'use strict';

    const IMG = {
        wave: '/images/icons/wayf-wave.png',
        search: '/images/icons/wayf-search.png',
        cheer: '/images/icons/wayf-cheer.png'
    };

    // Each target is a data-wf-tour="..." hook that exists in Home/Index.cshtml or _Layout.cshtml.
    // Nav targets exist twice (tablet rail + bottom pill); the first *visible* one is used.
    const STEPS = [
        {
            img: 'wave', target: null,
            title: 'Hi, I\u2019m Wayf!',
            text: 'Your crunchy commute buddy. Quick tour? It\u2019ll take less than a crumb of your time.'
        },
        {
            img: 'wave', target: 'pickup',
            title: 'Start here',
            text: 'Tell me where you\u2019re hopping on. I\u2019ll sniff out Wayfriends nearby.'
        },
        {
            img: 'search', target: 'search',
            title: 'Where to?',
            text: 'Type a destination and I\u2019ll hunt for parties heading your way.'
        },
        {
            img: 'search', target: 'discover',
            title: 'Find your Wayfriends',
            text: 'Hit Discover to see live parties on the map and split the fare fairly. Leave no crumb behind!'
        },
        {
            img: 'cheer', target: 'shortcuts',
            title: 'Shortcuts = speed',
            text: 'Save Home, Work and a fave spot. One tap and you\u2019re off.'
        },
        {
            img: 'search', target: 'safety',
            title: 'Safety first',
            text: 'SOS is one tap away, and you can report a Wayfriend right below it.'
        },
        {
            img: 'cheer', target: 'nav-plus',
            title: 'Make a party',
            text: 'Tap + to host your own 4 or 6-seater, or join one nearby.'
        },
        {
            img: 'wave', target: 'nav-messages',
            title: 'Chat it out',
            text: 'Your party chat lives here. Sort pickups without losing a crumb.'
        },
        {
            img: 'wave', target: 'nav-wallet',
            title: 'Wallet',
            text: 'Top up and settle your share. Fair splits, zero awkwardness.'
        },
        {
            img: 'cheer', target: 'nav-profile',
            title: 'Make it yours',
            text: 'Add your photo and bio so Wayfriends know who\u2019s riding. That\u2019s the tour. Let\u2019s roll!'
        }
    ];

    const PAD = 8;       // spotlight padding around target
    const GAP = 14;      // gap between target and bubble
    const EDGE = 12;     // min distance from viewport edges

    let userId = 'guest';
    let ui = null;
    let index = 0;
    let steps = [];
    let raf = 0;
    let lastFocus = null;

    const storageKey = () => `wafer_tour_v1_${userId}`;
    const reduceMotion = () => global.matchMedia && global.matchMedia('(prefers-reduced-motion: reduce)').matches;

    function readState() {
        try { return localStorage.getItem(storageKey()); } catch (_) { return null; }
    }
    function writeState(v) {
        try { localStorage.setItem(storageKey(), v); } catch (_) { /* storage blocked: tour may reappear */ }
    }

    function isVisible(el) {
        if (!el) return false;
        const r = el.getBoundingClientRect();
        if (r.width < 2 || r.height < 2) return false;
        const cs = getComputedStyle(el);
        return cs.visibility !== 'hidden' && cs.display !== 'none';
    }

    function findTarget(key) {
        if (!key) return null;
        const all = document.querySelectorAll(`[data-wf-tour="${key}"]`);
        for (const el of all) if (isVisible(el)) return el;
        return null;
    }

    function build() {
        const root = document.createElement('div');
        root.className = 'wft-root';
        root.innerHTML = `
            <div class="wft-block"></div>
            <div class="wft-spot" aria-hidden="true"></div>
            <div class="wft-card" role="dialog" aria-modal="true" aria-live="polite" aria-labelledby="wftTitle">
                <div class="wft-head">
                    <img class="wft-wayf" alt="Wayf the wafer mascot" width="72" height="72" />
                    <div class="wft-copy">
                        <div class="wft-step"></div>
                        <h3 class="wft-title" id="wftTitle"></h3>
                    </div>
                </div>
                <p class="wft-text"></p>
                <div class="wft-dots" aria-hidden="true"></div>
                <div class="wft-actions">
                    <button type="button" class="wft-skip">Skip</button>
                    <span class="wft-spacer"></span>
                    <button type="button" class="wft-back">Back</button>
                    <button type="button" class="wft-next"></button>
                </div>
            </div>`;
        document.body.appendChild(root);
        const q = s => root.querySelector(s);
        ui = {
            root,
            block: q('.wft-block'),
            spot: q('.wft-spot'),
            card: q('.wft-card'),
            img: q('.wft-wayf'),
            step: q('.wft-step'),
            title: q('.wft-title'),
            text: q('.wft-text'),
            dots: q('.wft-dots'),
            skip: q('.wft-skip'),
            back: q('.wft-back'),
            next: q('.wft-next')
        };
        ui.skip.addEventListener('click', () => finish('skipped'));
        ui.back.addEventListener('click', () => go(index - 1, -1));
        ui.next.addEventListener('click', () => {
            if (index >= steps.length - 1) finish('done');
            else go(index + 1, 1);
        });
        ui.block.addEventListener('click', e => e.stopPropagation());
    }

    function onKey(e) {
        if (!ui) return;
        if (e.key === 'Escape') { e.preventDefault(); finish('skipped'); }
        else if (e.key === 'ArrowRight') { e.preventDefault(); ui.next.click(); }
        else if (e.key === 'ArrowLeft' && index > 0) { e.preventDefault(); ui.back.click(); }
        else if (e.key === 'Tab') {
            // keep focus inside the bubble
            const f = Array.from(ui.card.querySelectorAll('button:not([disabled])')).filter(b => b.offsetParent !== null);
            if (!f.length) return;
            const first = f[0], last = f[f.length - 1];
            if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
            else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
            else if (!ui.card.contains(document.activeElement)) { e.preventDefault(); first.focus(); }
        }
    }

    function schedulePosition() {
        if (raf) return;
        raf = requestAnimationFrame(() => { raf = 0; position(); });
    }

    function position() {
        if (!ui) return;
        const step = steps[index];
        const target = step.el;
        const vw = global.innerWidth;
        const vh = global.innerHeight;

        const cardW = Math.min(340, vw - EDGE * 2);
        ui.card.style.width = cardW + 'px';
        const cardH = ui.card.offsetHeight;

        let left, top;

        if (!target) {
            ui.spot.classList.remove('is-on');
            ui.block.classList.add('is-dim');
            left = (vw - cardW) / 2;
            top = Math.max(EDGE, (vh - cardH) / 2);
        } else {
            ui.block.classList.remove('is-dim');
            const r = target.getBoundingClientRect();
            const sx = Math.max(0, r.left - PAD);
            const sy = Math.max(0, r.top - PAD);
            const sw = Math.min(vw - sx, r.width + PAD * 2);
            const sh = Math.min(vh - sy, r.height + PAD * 2);
            Object.assign(ui.spot.style, {
                left: sx + 'px', top: sy + 'px', width: sw + 'px', height: sh + 'px'
            });
            ui.spot.classList.add('is-on');

            const below = vh - (sy + sh) - GAP - EDGE;
            const above = sy - GAP - EDGE;
            left = Math.min(vw - cardW - EDGE, Math.max(EDGE, r.left + r.width / 2 - cardW / 2));

            if (below >= cardH) top = sy + sh + GAP;
            else if (above >= cardH) top = sy - GAP - cardH;
            else top = (sy + sh / 2 < vh / 2) ? vh - cardH - EDGE : EDGE; // no room: dock opposite side
        }

        ui.card.style.transform = `translate(${Math.round(left)}px, ${Math.round(top)}px)`;
    }

    function resolveSteps() {
        // Drop steps whose target isn't on this page / viewport (keep the target-less intro).
        return STEPS
            .map(s => ({ ...s, el: findTarget(s.target) }))
            .filter(s => !s.target || s.el);
    }

    function render() {
        const step = steps[index];
        ui.img.src = IMG[step.img] || IMG.wave;
        ui.img.classList.remove('wft-pop');
        void ui.img.offsetWidth; // restart pop animation
        ui.img.classList.add('wft-pop');
        ui.step.textContent = `Step ${index + 1} of ${steps.length}`;
        ui.title.textContent = step.title;
        ui.text.textContent = step.text;
        ui.back.hidden = index === 0;
        ui.skip.hidden = index === steps.length - 1;
        ui.next.textContent = index === 0 ? 'Show me around' : (index === steps.length - 1 ? 'Let\u2019s go!' : 'Next');
        ui.dots.innerHTML = steps.map((_, i) => `<i class="${i === index ? 'on' : ''}"></i>`).join('');
    }

    function go(i, dir) {
        if (i < 0 || i >= steps.length) return;
        index = i;
        const step = steps[index];
        if (step.target) {
            // refresh in case layout changed (e.g. rotated device) and bring it into view
            step.el = findTarget(step.target) || step.el;
            const r = step.el.getBoundingClientRect();
            const fixed = getComputedStyle(step.el).position === 'fixed' || !!step.el.closest('.wafer-bottom-nav, .wafer-tablet-rail');
            if (!fixed && (r.top < 70 || r.bottom > global.innerHeight - 90)) {
                step.el.scrollIntoView({ block: r.height > global.innerHeight * 0.5 ? 'start' : 'center', inline: 'nearest', behavior: 'auto' });
            }
        }
        render();
        position();
        ui.next.focus({ preventScroll: true });
    }

    function finish(state) {
        writeState(state);
        if (!ui) return;
        global.removeEventListener('resize', schedulePosition);
        global.removeEventListener('orientationchange', schedulePosition);
        document.removeEventListener('scroll', schedulePosition, true);
        document.removeEventListener('keydown', onKey, true);
        const root = ui.root;
        ui = null;
        root.classList.add('is-leaving');
        setTimeout(() => root.remove(), reduceMotion() ? 0 : 220);
        document.documentElement.classList.remove('wft-active');
        if (lastFocus && lastFocus.focus) { try { lastFocus.focus({ preventScroll: true }); } catch (_) { } }
        if (state === 'done' && global.showWaferToast) global.showWaferToast('Tour done. Leave no crumb behind!');
    }

    function start() {
        if (ui) return;
        steps = resolveSteps();
        if (!steps.length) return;
        lastFocus = document.activeElement;
        build();
        document.documentElement.classList.add('wft-active');
        global.addEventListener('resize', schedulePosition);
        global.addEventListener('orientationchange', schedulePosition);
        document.addEventListener('scroll', schedulePosition, true);
        document.addEventListener('keydown', onKey, true);
        // Place the card first without a slide-in from (0,0)
        ui.root.classList.add('is-placing');
        go(0, 1);
        requestAnimationFrame(() => requestAnimationFrame(() => ui && ui.root.classList.remove('is-placing')));
    }

    function modalOpen() {
        return !!document.querySelector('.modal.show');
    }

    const WaferTour = {
        // opts: { userId: string, autoStart: bool }
        init(opts) {
            opts = opts || {};
            userId = String(opts.userId || 'guest');
            document.addEventListener('click', e => {
                const btn = e.target.closest('[data-wf-tour-replay]');
                if (!btn) return;
                e.preventDefault();
                WaferTour.start();
            });
            if (opts.autoStart !== false && !readState()) {
                setTimeout(() => { if (!modalOpen()) start(); }, 900);
            }
        },
        start,
        reset() { try { localStorage.removeItem(storageKey()); } catch (_) { } },
        isCompleted() { return !!readState(); }
    };

    global.WaferTour = WaferTour;
})(window);
