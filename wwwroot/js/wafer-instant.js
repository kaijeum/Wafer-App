// WaferInstant: Planned / Instant Match mode switcher + one-click proximity matchmaking for Discover.
// Server endpoints: POST /Rides/InstantMatch, POST /Rides/StartInstantParty, POST /Rides/JoinParty (instant=true).
(function (global) {
    'use strict';

    const PUP_DEFAULT = { lat: 14.5995, lng: 121.0114 }; // PUP Sta. Mesa, Manila
    const GPS_TIMEOUT_MS = 6000;
    const IMG = { cheer: '/images/icons/wayf-cheer.png', search: '/images/icons/wayf-search.png', wave: '/images/icons/wayf-wave.png' };

    const $ = id => document.getElementById(id);
    const esc = s => String(s == null ? '' : s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

    let cfg = null;
    let mode = 'planned';
    let busy = false;
    let lastPos = null;       // { lat, lng, source }
    let lastResult = null;
    let shownIndex = 0;
    let routeWasOpen = false;
    let modal = null;

    function token() {
        return document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
    }

    async function post(url, fields) {
        const fd = new FormData();
        Object.entries(fields).forEach(([k, v]) => { if (v !== null && v !== undefined && v !== '') fd.append(k, v); });
        fd.append('__RequestVerificationToken', token());
        const res = await fetch(url, { method: 'POST', headers: { 'X-Requested-With': 'XMLHttpRequest' }, body: fd });
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        return res.json();
    }

    function toast(msg) { if (global.showWaferToast) global.showWaferToast(msg); }

    // ---- status line ------------------------------------------------------
    function setStatus(kind, html) {
        const el = $('instantStatus');
        if (!el) return;
        el.className = `wf-instant-status is-${kind}`;
        el.innerHTML = html || '';
        el.classList.toggle('d-none', !html);
    }

    function setBusy(on) {
        busy = on;
        const btn = $('instantFindBtn');
        if (btn) {
            btn.disabled = on;
            btn.classList.toggle('is-searching', on);
            btn.querySelector('[data-label]').textContent = on ? 'Searching nearby...' : 'Find my match now';
        }
    }

    // ---- geolocation with graceful fallback --------------------------------
    function getPosition() {
        const saved = () => {
            const lat = Number(cfg.savedLat), lng = Number(cfg.savedLng);
            return (Number.isFinite(lat) && Number.isFinite(lng) && !(lat === 0 && lng === 0))
                ? { lat, lng, source: 'saved' }
                : { lat: PUP_DEFAULT.lat, lng: PUP_DEFAULT.lng, source: 'default' };
        };
        return new Promise(resolve => {
            if (!navigator.geolocation) { resolve({ ...saved(), denied: false, unsupported: true }); return; }
            let settled = false;
            const done = v => { if (!settled) { settled = true; resolve(v); } };
            const timer = setTimeout(() => done({ ...saved(), denied: false, timedOut: true }), GPS_TIMEOUT_MS + 500);
            navigator.geolocation.getCurrentPosition(
                pos => { clearTimeout(timer); done({ lat: pos.coords.latitude, lng: pos.coords.longitude, source: 'gps' }); },
                err => { clearTimeout(timer); done({ ...saved(), denied: err && err.code === 1 }); },
                { enableHighAccuracy: true, timeout: GPS_TIMEOUT_MS, maximumAge: 30000 }
            );
        });
    }

    function positionNotice(pos) {
        if (pos.source === 'gps') return '';
        const where = pos.source === 'saved' ? 'your saved pickup' : 'PUP Sta. Mesa, Manila';
        const why = pos.denied ? 'Location permission is off' : 'GPS is unavailable';
        return `${why}. Searching around ${where}.`;
    }

    // ---- mode switching ----------------------------------------------------
    function setMode(next, opts) {
        opts = opts || {};
        if (next === mode && !opts.force) return;
        mode = next;
        const root = $('discoverRoot');
        root?.classList.toggle('wf-mode-instant', mode === 'instant');
        document.querySelectorAll('[data-wf-mode]').forEach(b => {
            const on = b.dataset.wfMode === mode;
            b.classList.toggle('is-active', on);
            b.setAttribute('aria-selected', on ? 'true' : 'false');
        });

        const collapseEl = $('discoverRouteCollapse');
        if (collapseEl && global.bootstrap) {
            const inst = global.bootstrap.Collapse.getOrCreateInstance(collapseEl, { toggle: false });
            if (mode === 'instant') { routeWasOpen = collapseEl.classList.contains('show'); inst.show(); }
            else if (!routeWasOpen) inst.hide();
        }
        if (mode !== 'instant') {
            cfg.mapMgr?.hideRadar?.();
            setStatus('idle', '');
        } else {
            // Show the radar immediately around the best-known position so the map feels alive
            const lat = Number(cfg.savedLat), lng = Number(cfg.savedLng);
            if (Number.isFinite(lat) && Number.isFinite(lng)) cfg.mapMgr?.showRadar?.(lat, lng, cfg.radiusKm, { pulse: false });
        }

        if (!opts.silent) {
            const url = new URL(location.href);
            if (mode === 'instant') url.searchParams.set('mode', 'instant'); else url.searchParams.delete('mode');
            url.searchParams.delete('autostart'); url.searchParams.delete('retry');
            history.replaceState(null, '', url);
        }
        setTimeout(() => cfg.mapMgr?.invalidateSize?.(), 250);
    }

    // ---- modal rendering ----------------------------------------------------
    function avatarHtml(m) {
        return `<span class="wf-avatar flex-shrink-0" style="width:44px;height:44px;font-size:15px;background:linear-gradient(135deg,#CA7B42,#823919);">
            ${m.hostAvatarUrl ? `<img src="${esc(m.hostAvatarUrl)}" alt="" onerror="this.remove();" />` : ''}
            <span class="wf-avatar-initials">${esc(m.hostInitials)}</span></span>`;
    }

    function matchCardHtml(r, idx) {
        const m = r.matches[idx];
        const alts = r.matches.map((x, i) => ({ x, i })).filter(o => o.i !== idx);
        return `
        <div class="wf-match-hero">
            <img src="${IMG.cheer}" alt="Wayf cheering" class="wf-match-wayf" />
            <div class="min-w-0">
                <div class="wf-match-kicker">${m.isInstant ? 'Instant party found' : 'Match found'}</div>
                <h3 class="wf-match-title text-truncate">${esc(m.hostName)}'s party</h3>
                <div class="wf-match-sub">${m.seatsLeft} seat${m.seatsLeft === 1 ? '' : 's'} left &bull; ${m.seaterTier}-seater</div>
            </div>
        </div>
        <div class="wf-party-route-box d-flex flex-column gap-1 mt-2">
            <div class="d-flex align-items-center gap-2 min-w-0"><span class="wf-party-dot is-origin"></span><span class="small fw-semibold text-truncate">${esc(m.origin)}</span></div>
            <div class="d-flex align-items-center gap-2 min-w-0"><span class="wf-party-dot is-dest"></span><span class="small fw-bold text-truncate" style="color:var(--wafer-dark);">${esc(m.destination)}</span></div>
        </div>
        <div class="wf-match-stats">
            <div class="wf-match-stat"><span class="k">DISTANCE</span><span class="v">${esc(m.distanceLabel)}</span></div>
            <div class="wf-match-stat"><span class="k">DEPARTS</span><span class="v"><span class="wf-timer wf-timer-badge is-plain" data-wf-timer="badge" data-departure-utc="${esc(m.departureUtc)}" data-state="on-track">--:--</span></span></div>
            <div class="wf-match-stat"><span class="k">YOUR SHARE</span><span class="v" style="color:var(--wafer-brown);">&#8369;${Math.round(m.splitFare)}</span></div>
        </div>
        <button type="button" class="btn wafer-primary-btn w-100 wafer-tap py-2 mt-3" data-instant-join="${m.partyId}">Join Now</button>
        ${alts.length ? `<div class="wf-match-alts"><div class="wf-match-alts-title">Other nearby matches</div>${alts.map(o => `
            <button type="button" class="wf-match-alt" data-instant-show="${o.i}">
                <span class="min-w-0"><strong class="text-truncate d-block">${esc(o.x.hostName)}</strong><span class="text-muted">${esc(o.x.distanceLabel)} &bull; &#8369;${Math.round(o.x.splitFare)}</span></span>
                <i class="bi bi-chevron-right"></i>
            </button>`).join('')}</div>` : ''}`;
    }

    function noMatchHtml(r) {
        const dest = r.hasDestination && r.destinationLabel ? `heading to <strong>${esc(r.destinationLabel)}</strong> ` : '';
        return `
        <div class="wf-match-hero is-empty">
            <img src="${IMG.search}" alt="Wayf searching" class="wf-match-wayf" />
            <div>
                <div class="wf-match-kicker">No open party yet</div>
                <h3 class="wf-match-title">Nobody ${dest}within ${Number(r.radiusKm).toFixed(1)} km right now.</h3>
            </div>
        </div>
        <p class="small text-muted mt-2 mb-3">Be the first crumb. Start an Instant party here and Wayfriends nearby can jump in. It leaves in 10 minutes.</p>
        <button type="button" class="btn wafer-primary-btn w-100 wafer-tap py-2" data-instant-start>Start an Instant Party Here</button>
        <button type="button" class="btn btn-link w-100 text-decoration-none small fw-semibold mt-1" data-instant-retry>Search again</button>`;
    }

    function openModal(html) {
        const body = $('instantModalBody');
        if (!body) return;
        body.innerHTML = html;
        if (!modal && global.bootstrap) modal = global.bootstrap.Modal.getOrCreateInstance($('instantMatchModal'));
        modal?.show();
        global.WaferTimer?.tickAll();
    }

    function renderResult(idx) {
        shownIndex = idx || 0;
        const body = $('instantModalBody');
        if (!lastResult) return;
        if (lastResult.status === 'matched') {
            if (body && $('instantMatchModal')?.classList.contains('show')) { body.innerHTML = matchCardHtml(lastResult, shownIndex); global.WaferTimer?.tickAll(); }
            else openModal(matchCardHtml(lastResult, shownIndex));
        } else {
            openModal(noMatchHtml(lastResult));
        }
    }

    // ---- main flow -----------------------------------------------------------
    async function findMatch() {
        if (busy) return;
        setBusy(true);
        modal?.hide();
        setStatus('searching', '<span class="wf-spinner"></span> Locating you...');

        const pos = await getPosition();
        lastPos = pos;
        cfg.mapMgr?.showRadar?.(pos.lat, pos.lng, cfg.radiusKm, { pulse: true, fit: true });

        const notice = positionNotice(pos);
        setStatus('searching', `<span class="wf-spinner"></span> Scanning ${Number(cfg.radiusKm).toFixed(1)} km around you...${notice ? `<div class="wf-instant-note">${esc(notice)}</div>` : ''}`);

        const destLat = $('discDestLat')?.value, destLng = $('discDestLng')?.value;
        const hasTypedDest = ($('discDestInput')?.value || '').trim().length > 0;

        let r;
        try {
            r = await post('/Rides/InstantMatch', {
                lat: pos.lat, lng: pos.lng,
                destLat: hasTypedDest ? destLat : '', destLng: hasTypedDest ? destLng : ''
            });
        } catch (e) {
            setBusy(false);
            setStatus('error', 'Could not search right now. Please try again.');
            return;
        }
        setBusy(false);
        lastResult = r;
        if (r.serverNowUtc) global.WaferTimer?.syncServerClock(r.serverNowUtc);
        if (r.radiusKm) { cfg.radiusKm = r.radiusKm; cfg.mapMgr?.showRadar?.(r.lat, r.lng, r.radiusKm, { pulse: true, fit: true }); }

        const hint = [];
        if (notice) hint.push(esc(notice));
        if (!r.hasDestination) hint.push('No destination set. Showing everything nearby. <a href="#" data-instant-setdest>Set one</a> for better matches.');

        if (r.status === 'already_in_party') {
            cfg.mapMgr?.hideRadar?.();
            setStatus('info', `${esc(r.message)} <a href="${esc(r.url)}" class="fw-bold">Go to my party</a>`);
            return;
        }

        setStatus(r.status === 'matched' ? 'success' : 'idle',
            (r.status === 'matched' ? `Found ${r.matches.length} match${r.matches.length === 1 ? '' : 'es'} near you.` : 'No open parties match right now.') +
            (hint.length ? `<div class="wf-instant-note">${hint.join('<br>')}</div>` : ''));
        renderResult(0);
    }

    function joinNow(partyId) {
        const form = $('instantJoinForm');
        if (!form) return;
        form.querySelector('[name="id"]').value = partyId;
        form.querySelector('[name="fromLat"]').value = lastPos ? lastPos.lat : '';
        form.querySelector('[name="fromLng"]').value = lastPos ? lastPos.lng : '';
        document.querySelectorAll('[data-instant-join]').forEach(b => { b.disabled = true; b.textContent = 'Joining...'; });
        form.submit();
    }

    async function reverseLabel(lat, lng) {
        try {
            const ctl = new AbortController();
            const t = setTimeout(() => ctl.abort(), 3000);
            const res = await fetch(`/api/locations/reverse?lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}`, { signal: ctl.signal });
            clearTimeout(t);
            if (res.ok) { const d = await res.json(); if (d && d.address) return d.address; }
        } catch (_) { /* fall through */ }
        return '';
    }

    async function startInstantParty(btn) {
        if (btn) { btn.disabled = true; btn.textContent = 'Creating your party...'; }
        const pos = lastPos || await getPosition();
        const originLabel = pos.source === 'gps' ? await reverseLabel(pos.lat, pos.lng) : (($('discPickupInput')?.value || '').trim());
        const hasTypedDest = ($('discDestInput')?.value || '').trim().length > 0;
        try {
            const r = await post('/Rides/StartInstantParty', {
                lat: pos.lat, lng: pos.lng, originLabel,
                destLat: hasTypedDest ? $('discDestLat')?.value : '',
                destLng: hasTypedDest ? $('discDestLng')?.value : '',
                destLabel: hasTypedDest ? $('discDestInput')?.value : ''
            });
            if (r.url) { location.href = r.url; return; }
            throw new Error('no url');
        } catch (_) {
            if (btn) { btn.disabled = false; btn.textContent = 'Start an Instant Party Here'; }
            toast('Could not start the party. Please try again.');
        }
    }

    function onClick(e) {
        const t = e.target.closest('[data-wf-mode],[data-instant-join],[data-instant-show],[data-instant-start],[data-instant-retry],[data-instant-setdest],#instantFindBtn');
        if (!t) return;
        if (t.matches('[data-wf-mode]')) { setMode(t.dataset.wfMode); return; }
        if (t.id === 'instantFindBtn') { findMatch(); return; }
        if (t.matches('[data-instant-join]')) { joinNow(t.dataset.instantJoin); return; }
        if (t.matches('[data-instant-show]')) { renderResult(Number(t.dataset.instantShow)); return; }
        if (t.matches('[data-instant-start]')) { startInstantParty(t); return; }
        if (t.matches('[data-instant-retry]')) { findMatch(); return; }
        if (t.matches('[data-instant-setdest]')) {
            e.preventDefault();
            const input = $('discDestInput');
            if (input) { input.scrollIntoView({ block: 'center', behavior: 'smooth' }); setTimeout(() => input.focus({ preventScroll: true }), 350); }
        }
    }

    const WaferInstant = {
        // cfg: { mapMgr, radiusKm, savedLat, savedLng }
        init(config) {
            cfg = Object.assign({ radiusKm: 2.0 }, config);
            document.addEventListener('click', onClick);
            const q = new URLSearchParams(location.search);
            if (q.get('mode') === 'instant') {
                setMode('instant', { force: true, silent: true });
                if (q.get('autostart') === '1' || q.get('retry') === '1') setTimeout(findMatch, 500);
            }
        },
        setMode,
        findMatch
    };

    global.WaferInstant = WaferInstant;
})(window);
