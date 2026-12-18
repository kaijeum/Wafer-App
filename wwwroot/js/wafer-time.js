// WaferTimer: server-authoritative departure countdown, rider proximity / ETA and live SignalR wiring.
//
// Markup contract
//   Countdown elements:   [data-departure-utc="2026-01-01T10:00:00.0000000Z"]
//       data-wf-timer="badge"   -> compact pill, text "Departs in MM:SS"
//       data-wf-timer="banner"  -> big clock; may carry data-eta-sec (viewer's walking ETA to the hub)
//       children: [data-wf-timer-text] [data-wf-state-label] [data-wf-local-time]
//   Rider rows (MyParty): [data-rider-id] with children [data-rider-dist] [data-rider-pill]
//
// Remaining time is always (departureUtc - serverNow); serverNow = Date.now() + offset, where the offset is
// learned from the server clock (data-server-now / hub payloads) so a wrong client clock cannot skew it.
(function (global) {
    'use strict';

    const WALK_M_PER_MIN = 80;     // ~4.8 km/h
    const ARRIVED_M = 50;
    const LEAVE_SOON_SEC = 10 * 60;
    const ETA_MARGIN_SEC = 2 * 60;

    // ---- clock ------------------------------------------------------------
    let clockOffsetMs = 0;
    function syncServerClock(serverNowUtc) {
        const t = Date.parse(serverNowUtc);
        if (!Number.isNaN(t)) clockOffsetMs = t - Date.now();
    }
    const now = () => Date.now() + clockOffsetMs;

    // ---- pure helpers -----------------------------------------------------
    function haversineMeters(lat1, lon1, lat2, lon2) {
        const R = 6371000;
        const toRad = d => d * Math.PI / 180;
        const dLat = toRad(lat2 - lat1);
        const dLon = toRad(lon2 - lon1);
        const a = Math.sin(dLat / 2) ** 2 +
            Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLon / 2) ** 2;
        return 2 * R * Math.asin(Math.min(1, Math.sqrt(a)));
    }

    function etaSecondsForMeters(meters) {
        return meters <= ARRIVED_M ? 0 : Math.round(meters / WALK_M_PER_MIN * 60);
    }

    function formatCountdown(ms) {
        const total = Math.max(0, Math.floor(ms / 1000));
        const h = Math.floor(total / 3600);
        const m = Math.floor((total % 3600) / 60);
        const s = total % 60;
        const pad = n => String(n).padStart(2, '0');
        return h > 0 ? `${h}:${pad(m)}:${pad(s)}` : `${pad(m)}:${pad(s)}`;
    }

    function formatMinutes(min) {
        if (min < 60) return `${min} min`;
        const h = Math.floor(min / 60);
        const m = min % 60;
        return m ? `${h} h ${m} min` : `${h} h`;
    }

    // "120m away · ~2 min walk" / "Arrived at hub"
    function describeProximity(meters, hasLive) {
        if (meters <= ARRIVED_M) return 'Arrived at hub';
        const dist = meters < 1000 ? `${Math.round(meters)}m` : `${(meters / 1000).toFixed(1)} km`;
        const mins = Math.max(1, Math.ceil(meters / WALK_M_PER_MIN));
        return `${dist} away \u00b7 ~${formatMinutes(mins)} walk${hasLive === false ? ' \u00b7 saved spot' : ''}`;
    }

    // States: on-track | leave-soon | running-late | departed
    function computeState(remainingSec, etaSec) {
        if (remainingSec <= 0) return 'departed';
        const eta = Number.isFinite(etaSec) ? etaSec : null;
        if (eta !== null && eta > remainingSec) return 'running-late';
        if (remainingSec <= LEAVE_SOON_SEC) return 'leave-soon';                     // 10 min or less on the clock
        if (eta !== null && remainingSec - eta <= ETA_MARGIN_SEC) return 'leave-soon'; // ETA within 2 min of departure
        return 'on-track';
    }

    const STATE_LABEL = {
        'on-track': 'On Track',
        'leave-soon': 'Leave Soon',
        'running-late': 'Running Late',
        'departed': 'Departed'
    };

    // ---- countdown ticking ------------------------------------------------
    function tickElement(el) {
        const dep = Date.parse(el.getAttribute('data-departure-utc'));
        if (Number.isNaN(dep)) return;
        const remainingMs = dep - now();
        const remainingSec = Math.ceil(remainingMs / 1000);
        const etaAttr = el.getAttribute('data-eta-sec');
        const etaSec = etaAttr === null || etaAttr === '' ? null : Number(etaAttr);
        const state = computeState(remainingSec, etaSec);

        if (el.getAttribute('data-state') !== state) el.setAttribute('data-state', state);

        const mode = el.getAttribute('data-wf-timer') || 'badge';
        const clock = formatCountdown(remainingMs);
        const textEl = el.querySelector('[data-wf-timer-text]') || el;
        if (mode === 'badge') {
            textEl.textContent = state === 'departed' ? 'Departed' : `Departs in ${clock}`;
        } else if (mode === 'banner') {
            textEl.textContent = clock;
        } // 'state-only' elements just show the state label below

        const labelEl = el.querySelector('[data-wf-state-label]');
        if (labelEl) labelEl.textContent = STATE_LABEL[state];

        const localEl = el.querySelector('[data-wf-local-time]');
        if (localEl && !localEl.dataset.filled) {
            localEl.textContent = new Date(dep).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
            localEl.dataset.filled = '1';
        }

        // Per-rider pills react to the same clock
        const scope = el.closest('[data-wf-timer-scope]');
        if (scope) refreshRiderPills(scope, remainingSec);
    }

    function tickAll() {
        document.querySelectorAll('[data-departure-utc]').forEach(tickElement);
    }

    let tickHandle = null;
    function startTicking() {
        if (tickHandle) return;
        tickAll();
        tickHandle = setInterval(tickAll, 1000);
        document.addEventListener('visibilitychange', () => { if (!document.hidden) tickAll(); });
    }

    // ---- rider rows -------------------------------------------------------
    function riderRow(root, userId) {
        return Array.from(root.querySelectorAll('[data-rider-id]')).find(r => r.getAttribute('data-rider-id') === userId) || null;
    }

    function pillFor(row, remainingSec) {
        const arrived = row.getAttribute('data-arrived') === '1';
        const etaSec = Number(row.getAttribute('data-eta-sec'));
        let state;
        let label;
        if (arrived) { state = 'arrived'; label = 'Arrived'; }
        else {
            const s = computeState(remainingSec, etaSec);
            state = s === 'departed' ? 'running-late' : s;
            label = STATE_LABEL[state];
        }
        return { state, label };
    }

    function refreshRiderPills(scope, remainingSec) {
        scope.querySelectorAll('[data-rider-id]').forEach(row => {
            const pill = row.querySelector('[data-rider-pill]');
            if (!pill) return;
            const { state, label } = pillFor(row, remainingSec);
            if (pill.getAttribute('data-state') !== state) pill.setAttribute('data-state', state);
            if (pill.textContent !== label) pill.textContent = label;
        });
    }

    function applyRider(scope, rider, opts) {
        const row = riderRow(scope, rider.userId);
        if (!row) return;
        row.setAttribute('data-arrived', rider.arrived ? '1' : '0');
        row.setAttribute('data-eta-sec', String(rider.etaSeconds));
        row.setAttribute('data-distance-m', String(rider.distanceMeters));
        row.classList.toggle('is-arrived', !!rider.arrived);
        const distEl = row.querySelector('[data-rider-dist]');
        if (distEl) distEl.textContent = describeProximity(rider.distanceMeters, rider.hasLiveLocation);

        // The viewer's own ETA drives the banner badge state
        if (opts && rider.userId === opts.viewerId) {
            const banner = scope.querySelector('[data-wf-timer="banner"]');
            if (banner) banner.setAttribute('data-eta-sec', String(rider.etaSeconds));
            const here = row.querySelector('[data-wf-checkin]');
            if (here) here.classList.toggle('d-none', !!rider.arrived);
        }

        const arrivedCount = scope.querySelectorAll('[data-rider-id][data-arrived="1"]').length;
        const total = scope.querySelectorAll('[data-rider-id]').length;
        const summary = scope.querySelector('[data-wf-arrived-summary]');
        if (summary) summary.textContent = `${arrivedCount}/${total} at the hub`;
        tickAll();
    }

    // ---- live wiring (SignalR + geolocation) ------------------------------
    function connectProximity(opts) {
        const scope = opts.scope || document.querySelector('[data-wf-timer-scope]');
        if (!scope || !global.signalR) return null;

        const api = { conn: null, watchId: null, lastSent: 0, lastLat: null, lastLng: null };

        // Fill every row from server-rendered numbers right away (before the hub answers)
        scope.querySelectorAll('[data-rider-id]').forEach(row => {
            applyRider(scope, {
                userId: row.getAttribute('data-rider-id'),
                distanceMeters: Number(row.getAttribute('data-distance-m')),
                etaSeconds: Number(row.getAttribute('data-eta-sec')),
                arrived: row.getAttribute('data-arrived') === '1',
                hasLiveLocation: row.getAttribute('data-live') === '1'
            }, opts);
        });

        const conn = new signalR.HubConnectionBuilder().withUrl('/rideHub').withAutomaticReconnect().build();
        api.conn = conn;

        conn.on('RiderLocationUpdated', payload => {
            if (!payload || payload.rideSessionId !== opts.rideId || !payload.rider) return;
            if (payload.serverNowUtc) syncServerClock(payload.serverNowUtc);
            applyRider(scope, payload.rider, opts);
        });

        const join = () => conn.invoke('JoinProximityGroup', opts.rideId).then(snap => {
            if (!snap) return;
            if (snap.serverNowUtc) syncServerClock(snap.serverNowUtc);
            (snap.riders || []).forEach(r => applyRider(scope, r, opts));
        }).catch(() => { });

        conn.onreconnected(join);
        conn.start().then(join).catch(() => { });

        // Send a location fix (also used by tests: WaferTimer.instance.sendLocation(lat, lng))
        api.sendLocation = function (lat, lng) {
            if (conn.state !== signalR.HubConnectionState.Connected) return Promise.resolve();
            api.lastSent = Date.now();
            api.lastLat = lat;
            api.lastLng = lng;
            return conn.invoke('UpdateLocation', opts.rideId, lat, lng).catch(() => { });
        };

        function optimisticSelf(lat, lng) {
            const meters = haversineMeters(lat, lng, opts.hubLat, opts.hubLng);
            applyRider(scope, {
                userId: opts.viewerId,
                distanceMeters: Math.round(meters),
                etaSeconds: etaSecondsForMeters(meters),
                arrived: meters <= ARRIVED_M,
                hasLiveLocation: true
            }, opts);
            return meters;
        }

        function onFix(pos) {
            const lat = pos.coords.latitude;
            const lng = pos.coords.longitude;
            optimisticSelf(lat, lng);
            const sinceMs = Date.now() - api.lastSent;
            const movedM = api.lastLat === null ? Infinity : haversineMeters(api.lastLat, api.lastLng, lat, lng);
            // First fix, or >= 8 s and moved >= 10 m, or a 30 s heartbeat
            if (sinceMs >= 30000 || (sinceMs >= 8000 && movedM >= 10) || api.lastLat === null) {
                api.sendLocation(lat, lng);
            }
        }

        const note = scope.querySelector('[data-wf-gps-note]');
        if (navigator.geolocation && opts.trackSelf !== false) {
            try {
                api.watchId = navigator.geolocation.watchPosition(
                    onFix,
                    err => {
                        if (note) {
                            note.textContent = err && err.code === 1
                                ? 'Location is off. Showing your last saved spot.'
                                : 'Waiting for GPS...';
                            note.classList.remove('d-none');
                        }
                    },
                    { enableHighAccuracy: true, maximumAge: 5000, timeout: 20000 }
                );
            } catch (_) { /* ignore */ }
        }

        // "I'm here" check-in: take a fresh fix and let the 50 m rule decide
        scope.querySelectorAll('[data-wf-checkin]').forEach(btn => {
            btn.addEventListener('click', () => {
                const toast = m => global.showWaferToast && global.showWaferToast(m);
                if (!navigator.geolocation) { toast('GPS is not available on this device.'); return; }
                btn.disabled = true;
                navigator.geolocation.getCurrentPosition(pos => {
                    btn.disabled = false;
                    const meters = optimisticSelf(pos.coords.latitude, pos.coords.longitude);
                    api.sendLocation(pos.coords.latitude, pos.coords.longitude);
                    toast(meters <= ARRIVED_M
                        ? 'Checked in! Your Wayfriends can see you at the hub.'
                        : `You're ${Math.round(meters)} m from the hub. Get within ${ARRIVED_M} m to check in.`);
                }, () => {
                    btn.disabled = false;
                    toast('Could not get your location. Check GPS permission.');
                }, { enableHighAccuracy: true, timeout: 10000, maximumAge: 0 });
            });
        });

        api.destroy = function () {
            if (api.watchId !== null && navigator.geolocation) navigator.geolocation.clearWatch(api.watchId);
            conn.stop();
        };

        WaferTimer.instance = api;
        return api;
    }

    const WaferTimer = {
        init(opts) {
            opts = opts || {};
            if (opts.serverNowUtc) syncServerClock(opts.serverNowUtc);
            startTicking();
        },
        syncServerClock,
        now,
        tickAll,
        connectProximity,
        // helpers (exported so other pages / tests can reuse them)
        haversineMeters,
        etaSecondsForMeters,
        formatCountdown,
        describeProximity,
        computeState,
        constants: { WALK_M_PER_MIN, ARRIVED_M },
        instance: null
    };

    global.WaferTimer = WaferTimer;
})(window);
