/* =========================================================
   WAFER LOCATION AUTOCOMPLETE, LEAFLET MAPS, TRACKERS & GRAB FARE ENGINE
   ========================================================= */
(function (global) {
    'use strict';

    const DEFAULT_PICKUP = { lat: 14.5995, lng: 121.0114, label: 'Anonas St, Sta. Mesa, Manila' };
    const DEFAULT_DEST = { lat: 14.6095, lng: 120.9917, label: 'Sampaloc, Manila' };

    const WaferGeo = {
        haversineKm(lat1, lon1, lat2, lon2) {
            const toRad = d => (d * Math.PI) / 180;
            const dLat = toRad(lat2 - lat1);
            const dLon = toRad(lon2 - lon1);
            const a =
                Math.sin(dLat / 2) * Math.sin(dLat / 2) +
                Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) *
                Math.sin(dLon / 2) * Math.sin(dLon / 2);
            return 6371.0 * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
        },

        estimateRoadKm(straightKm) {
            if (!straightKm || straightKm <= 0.05) return 0.2;
            return Math.round(straightKm * 1.26 * 100) / 100;
        },

        estimateDurationMins(roadKm) {
            if (!roadKm || roadKm <= 0.1) return 4;
            return Math.max(4, Math.round((roadKm / 18.0) * 60 + 2));
        },

        // Default radius is 1.5km - 2.0km for local trips and scales up for longer trips
        calcDefaultRadiusKm(tripKm) {
            if (!tripKm || tripKm <= 1.5) return 1.5;
            if (tripKm <= 5.0) {
                return Math.round((1.5 + ((tripKm - 1.5) / 3.5) * 0.5) * 10) / 10;
            }
            return Math.round(Math.min(12.0, 2.0 + (tripKm - 5.0) * 0.25) * 10) / 10;
        },

        // 2026 Philippines GrabCar Reference Rates (4-Seater & 6-Seater only; Premium removed):
        // GrabCar (4-seater): ₱65 base, ₱15/km, ₱2/min
        // GrabCar (6-seater): ₱75 base, ₱18/km, ₱2/min
        calcGrabFare(roadKm, durationMins, seaterTier, splitWays) {
            const tier = Number(seaterTier) === 6 ? 6 : 4;
            const km = Math.max(0.2, Math.round((Number(roadKm) || 0.2) * 100) / 100);
            const mins = durationMins && durationMins > 0
                ? Math.max(4, Math.round(durationMins))
                : this.estimateDurationMins(km);

            const baseFare = tier === 6 ? 75 : 65;
            const perKm = tier === 6 ? 18 : 15;
            const perMin = 2.0;
            const bookingFee = 0;
            const minFare = tier === 6 ? 95 : 80;

            const distanceFee = Math.round(km * perKm);
            const timeFee = Math.round(mins * perMin);
            const total = Math.max(minFare, Math.round(baseFare + distanceFee + timeFee + bookingFee));
            const peakHigh = Math.round(total * 1.25);

            const seats = Math.max(1, Math.min(tier, Number(splitWays) || tier));
            const splitFare = Math.ceil(total / seats);
            const splitFareHigh = Math.ceil(peakHigh / seats);
            const savings = Math.max(0, total - splitFare);

            return {
                seaterTier: tier,
                distanceKm: km,
                durationMinutes: mins,
                baseFare,
                distanceFee,
                timeFee,
                bookingFee,
                estimatedTotal: total,
                peakHighTotal: peakHigh,
                splitFare,
                splitFareHigh,
                soloSavings: savings,
                splitSeats: seats,
                recommendedRadiusKm: this.calcDefaultRadiusKm(km)
            };
        },

        calcProximity(straightKm, isHost) {
            if (isHost) return { minutes: 0, label: 'At your pickup pin' };
            const cleanKm = Math.max(0, Number.isFinite(Number(straightKm)) ? Number(straightKm) : 0);
            if (cleanKm < 0.04) return { minutes: 0, label: 'At pickup hub (<1 min)' };
            const streetKm = cleanKm * 1.25;
            if (streetKm <= 1.5) {
                const walkMins = Math.max(1, Math.round((streetKm / 4.5) * 60));
                return { minutes: walkMins, label: `~${walkMins} min walk` };
            }
            const approachMins = Math.max(2, Math.round((streetKm / 18.0) * 60 + 1));
            return { minutes: approachMins, label: `~${approachMins} min away` };
        },

        formatDepartureUtc(isoUtc, bookingUrgency, status) {
            const st = String(status || '').toLowerCase();
            if (st === 'completed') return 'Completed';
            if (st === 'boarded') return 'All boarded';
            if (st === 'cancelled') return 'Cancelled';
            if (st === 'expired') return 'Expired';
            if (!isoUtc) return bookingUrgency === 'Upcoming' ? 'Scheduled' : 'Leaving now';

            const dt = new Date(isoUtc);
            if (Number.isNaN(dt.getTime())) return bookingUrgency === 'Upcoming' ? 'Scheduled' : 'Leaving now';

            const diffMins = (dt.getTime() - Date.now()) / 60000;
            const isUpcoming = String(bookingUrgency || '').toLowerCase() === 'upcoming';
            const fmt = dt.toLocaleString([], { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });

            if (isUpcoming) {
                if (diffMins <= -5) return `${fmt} (Grace ended)`;
                if (diffMins <= 0) return `${fmt} (Departing now)`;
                if (diffMins <= 60) return `${fmt} (in ${Math.max(1, Math.round(diffMins))}m)`;
                return fmt;
            }
            if (diffMins <= 0.5) return 'Leaving now';
            const mins = Math.max(1, Math.round(diffMins));
            if (mins <= 60) return `In ${mins} min${mins === 1 ? '' : 's'}`;
            return fmt;
        }
    };

    // ---------------------------------------------------------
    // Google Maps API Key Verification & Fallback Guard
    // ---------------------------------------------------------
    const mapFailureCallbacks = new Set();
    let googleMapsState = 'idle'; // 'idle' | 'loading' | 'ready' | 'blocked'
    let googleMapsErrorReason = '';

    function notifyMapStatus(status, reason) {
        googleMapsState = status;
        if (reason) googleMapsErrorReason = reason;
        mapFailureCallbacks.forEach(fn => {
            try { fn(googleMapsState, googleMapsErrorReason); } catch (_) {}
        });
    }

    global.gm_authFailure = function () {
        const origin = global.location ? global.location.origin : 'current device origin';
        notifyMapStatus(
            'blocked',
            `Google Maps access was blocked for ${origin} (API key restriction, HTTP referrer mismatch, or billing). Switched to Wayfer Live Map fallback.`
        );
    };

    function ensureGoogleMapsChecked() {
        const cfg = global.__WAYFER_MAPS_CONFIG || {};
        if (!cfg.hasGoogleApiKey || !cfg.browserApiKey) {
            if (cfg.diagnosticNotice && !cfg.isHostInConfiguredReferrers) {
                notifyMapStatus('blocked', cfg.diagnosticNotice);
            }
            return;
        }
        if (googleMapsState !== 'idle') return;
        if (global.google && global.google.maps) {
            notifyMapStatus('ready', '');
            return;
        }
        googleMapsState = 'loading';
        const cbName = '__wayferGmapsInitCb';
        global[cbName] = function () {
            if (googleMapsState !== 'blocked') {
                notifyMapStatus('ready', '');
            }
        };
        const script = document.createElement('script');
        script.async = true;
        script.defer = true;
        script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(cfg.browserApiKey)}&libraries=places&loading=async&callback=${cbName}`;
        script.onerror = function () {
            notifyMapStatus('blocked', 'Unable to reach Google Maps API from this device. Using Wayfer Live Map fallback.');
        };
        document.head.appendChild(script);
    }

    function escHtml(str) {
        return String(str || '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    // ---------------------------------------------------------
    // Wayf marker helpers (color-coded pin + mascot)
    // ---------------------------------------------------------
    const WAYF_MARKER_IMG = '/images/icons/wayf-marker.png';
    const WAYF_PIN_COLORS = ['#E63946', '#60C5F1', '#F472B6', '#10B981', '#F59E0B', '#A855F7'];
    const WAYF_MARKER_SIZE = [44, 77];      // width, height of the marker box in px
    const WAYF_MARKER_ANCHOR = [22, 75];    // bottom-center of Wayf's feet
    const WAYF_TRAIL_MAX_POINTS = 30;

    // Deterministic color per member: same ID always maps to the same palette slot.
    function wayfColorFor(memberKey) {
        const key = String(memberKey == null ? '' : memberKey);
        let h = 5381;
        for (let i = 0; i < key.length; i++) {
            h = ((h << 5) + h + key.charCodeAt(i)) | 0; // djb2
        }
        return WAYF_PIN_COLORS[Math.abs(h) % WAYF_PIN_COLORS.length];
    }

    function wayfPinSvg(color) {
        return `<svg class="wf-pin-svg" viewBox="0 0 24 32" width="24" height="32" aria-hidden="true" focusable="false">` +
            `<path d="M12 1C5.9 1 1 5.8 1 11.8 1 19.9 12 31 12 31s11-11.1 11-19.2C23 5.8 18.1 1 12 1z" fill="${color}" stroke="#FFFFFF" stroke-width="1.6" stroke-linejoin="round"/>` +
            `<circle cx="12" cy="11.8" r="4.2" fill="#FFFFFF"/></svg>`;
    }

    function wayfMarkerHtml(color, extraClasses, metaText) {
        return `
            <div class="wafer-leaflet-wf wayf-marker ${extraClasses}" style="--wf-pin:${color}">
                <div class="wf-pin">${wayfPinSvg(color)}</div>
                <div class="wf-mascot"><img src="${WAYF_MARKER_IMG}" alt="" draggable="false" /></div>
                <span class="wf-meta">${metaText}</span>
            </div>`;
    }

    function iconForCategory(cat) {
        switch (cat) {
            case 'school': return 'bi-mortarboard-fill';
            case 'transit': return 'bi-train-front-fill';
            case 'mall': return 'bi-bag-fill';
            case 'airport': return 'bi-airplane-fill';
            default: return 'bi-geo-alt-fill';
        }
    }

    async function reverseGeocode(lat, lon) {
        try {
            const res = await fetch(`/api/locations/reverse?lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lon)}`);
            if (res.ok) {
                const data = await res.json();
                if (data && data.address) return data.address;
            }
        } catch (_) {
            // Fall through
        }
        return `${Number(lat).toFixed(4)}, ${Number(lon).toFixed(4)}`;
    }

    // ---------------------------------------------------------
    // Location Autocomplete Dropdown
    // ---------------------------------------------------------
    const WaferAutocomplete = {
        attach(options) {
            const input = typeof options.input === 'string' ? document.querySelector(options.input) : options.input;
            if (!input || input._waferAcBound) return null;
            input._waferAcBound = true;

            const latInput = options.latInput ? (typeof options.latInput === 'string' ? document.querySelector(options.latInput) : options.latInput) : null;
            const lonInput = options.lonInput ? (typeof options.lonInput === 'string' ? document.querySelector(options.lonInput) : options.lonInput) : null;
            const host = options.dropdownHost
                ? (typeof options.dropdownHost === 'string' ? document.querySelector(options.dropdownHost) : options.dropdownHost)
                : input.parentElement;

            if (host && getComputedStyle(host).position === 'static') {
                host.style.position = 'relative';
            }

            const dropdown = document.createElement('div');
            dropdown.className = 'wafer-loc-dropdown d-none';
            dropdown.setAttribute('role', 'listbox');
            (host || input.parentElement).appendChild(dropdown);

            let debounceTimer = null;
            let activeIndex = -1;
            let currentItems = [];
            let abortCtrl = null;

            function close() {
                dropdown.classList.add('d-none');
                activeIndex = -1;
            }

            function open() {
                dropdown.classList.remove('d-none');
            }

            function pickPlace(place) {
                input.value = place.fullAddress || place.name;
                input.dataset.lat = place.lat;
                input.dataset.lon = place.lon;
                if (latInput) latInput.value = place.lat;
                if (lonInput) lonInput.value = place.lon;
                close();
                if (typeof options.onSelect === 'function') {
                    options.onSelect(place);
                }
            }

            async function useCurrentGps() {
                close();
                const originalPlaceholder = input.placeholder;
                input.placeholder = 'Locating via GPS...';
                const applyCoords = async (lat, lon, toastMsg) => {
                    const address = await reverseGeocode(lat, lon);
                    input.placeholder = originalPlaceholder;
                    pickPlace({
                        name: address,
                        subtitle: 'Current GPS Location',
                        fullAddress: address,
                        lat,
                        lon,
                        category: 'gps'
                    });
                    if (global.showWaferToast) global.showWaferToast(toastMsg || 'Updated to current location');
                };

                if (!navigator.geolocation) {
                    await applyCoords(DEFAULT_PICKUP.lat, DEFAULT_PICKUP.lng, 'Using default Sta. Mesa location');
                    return;
                }

                navigator.geolocation.getCurrentPosition(
                    pos => applyCoords(pos.coords.latitude, pos.coords.longitude, 'Current GPS location locked'),
                    () => applyCoords(DEFAULT_PICKUP.lat, DEFAULT_PICKUP.lng, 'GPS unavailable — using Sta. Mesa hub'),
                    { enableHighAccuracy: true, timeout: 4500 }
                );
            }

            function render(items, queryText) {
                currentItems = items || [];
                activeIndex = -1;
                let html = '';

                if (options.showGps) {
                    html += `
                        <button type="button" class="wafer-loc-item wafer-loc-gps" data-action="gps">
                            <span class="wafer-loc-icon is-gps"><i class="bi bi-crosshair"></i></span>
                            <span class="min-w-0 flex-grow-1">
                                <span class="d-block fw-bold small text-truncate">Use current GPS location</span>
                                <span class="d-block text-muted text-truncate" style="font-size:0.7rem;">Live device pin + street lookup</span>
                            </span>
                        </button>`;
                }

                if (Array.isArray(options.shortcuts) && options.shortcuts.length && (!queryText || queryText.length < 2)) {
                    options.shortcuts.filter(s => s && s.address).forEach(s => {
                        html += `
                            <button type="button" class="wafer-loc-item" data-shortcut-addr="${escHtml(s.address)}">
                                <span class="wafer-loc-icon"><i class="bi ${escHtml(s.icon || 'bi-bookmark-fill')}"></i></span>
                                <span class="min-w-0 flex-grow-1">
                                    <span class="d-block fw-bold small text-truncate">${escHtml(s.label)}</span>
                                    <span class="d-block text-muted text-truncate" style="font-size:0.7rem;">${escHtml(s.address)}</span>
                                </span>
                            </button>`;
                    });
                }

                if (currentItems.length === 0) {
                    html += `<div class="px-3 py-2 small text-muted">No matching places found. Try typing a street, campus, or mall.</div>`;
                } else {
                    currentItems.forEach((item, idx) => {
                        const distBadge = item.distanceKm != null
                            ? `<span class="wafer-loc-dist">${Number(item.distanceKm).toFixed(1)} km</span>`
                            : '';
                        html += `
                            <button type="button" class="wafer-loc-item" data-idx="${idx}" role="option">
                                <span class="wafer-loc-icon"><i class="bi ${iconForCategory(item.category)}"></i></span>
                                <span class="min-w-0 flex-grow-1">
                                    <span class="d-block fw-bold small text-truncate">${escHtml(item.name)}</span>
                                    <span class="d-block text-muted text-truncate" style="font-size:0.7rem;">${escHtml(item.subtitle || item.fullAddress)}</span>
                                </span>
                                ${distBadge}
                            </button>`;
                    });
                }

                dropdown.innerHTML = html;
                open();

                dropdown.querySelectorAll('.wafer-loc-item').forEach(btn => {
                    btn.addEventListener('mousedown', async (e) => {
                        e.preventDefault();
                        if (btn.dataset.action === 'gps') {
                            await useCurrentGps();
                            return;
                        }
                        if (btn.dataset.shortcutAddr) {
                            const addr = btn.dataset.shortcutAddr;
                            const res = await fetchSuggestions(addr);
                            if (res && res[0]) {
                                pickPlace(res[0]);
                            } else {
                                pickPlace({ name: addr, fullAddress: addr, lat: DEFAULT_PICKUP.lat, lon: DEFAULT_PICKUP.lng });
                            }
                            return;
                        }
                        const idx = Number(btn.dataset.idx);
                        if (!Number.isNaN(idx) && currentItems[idx]) {
                            pickPlace(currentItems[idx]);
                        }
                    });
                });
            }

            async function fetchSuggestions(query) {
                if (abortCtrl) abortCtrl.abort();
                abortCtrl = new AbortController();
                const bias = typeof options.getBiasCoords === 'function'
                    ? options.getBiasCoords()
                    : { lat: DEFAULT_PICKUP.lat, lon: DEFAULT_PICKUP.lng };

                try {
                    const url = `/api/locations/search?q=${encodeURIComponent(query || '')}&lat=${encodeURIComponent(bias.lat)}&lon=${encodeURIComponent(bias.lon)}`;
                    const res = await fetch(url, { signal: abortCtrl.signal });
                    if (!res.ok) return [];
                    return await res.json();
                } catch (err) {
                    if (err && err.name === 'AbortError') return null;
                    return [];
                }
            }

            async function refreshSuggestions() {
                const q = input.value.trim();
                dropdown.innerHTML = `<div class="px-3 py-2 small text-muted d-flex align-items-center gap-2"><span class="spinner-border spinner-border-sm"></span>Searching places...</div>`;
                open();
                const items = await fetchSuggestions(q);
                if (items !== null) render(items, q);
            }

            input.addEventListener('focus', () => {
                refreshSuggestions();
            });

            input.addEventListener('input', () => {
                clearTimeout(debounceTimer);
                debounceTimer = setTimeout(refreshSuggestions, 220);
            });

            input.addEventListener('keydown', (e) => {
                const optionBtns = Array.from(dropdown.querySelectorAll('.wafer-loc-item[data-idx]'));
                if (!optionBtns.length || dropdown.classList.contains('d-none')) return;

                if (e.key === 'ArrowDown') {
                    e.preventDefault();
                    activeIndex = (activeIndex + 1) % optionBtns.length;
                } else if (e.key === 'ArrowUp') {
                    e.preventDefault();
                    activeIndex = (activeIndex - 1 + optionBtns.length) % optionBtns.length;
                } else if (e.key === 'Enter' && activeIndex >= 0 && currentItems[activeIndex]) {
                    e.preventDefault();
                    pickPlace(currentItems[activeIndex]);
                    return;
                } else if (e.key === 'Escape') {
                    close();
                    return;
                } else {
                    return;
                }

                optionBtns.forEach((b, idx) => b.classList.toggle('is-active', idx === activeIndex));
                if (optionBtns[activeIndex]) optionBtns[activeIndex].scrollIntoView({ block: 'nearest' });
            });

            input.addEventListener('blur', () => {
                setTimeout(close, 160);
            });

            return { close, refresh: refreshSuggestions, useCurrentGps };
        }
    };

    // ---------------------------------------------------------
    // Leaflet Interactive Map Manager + Google-Maps-Style Trackers
    // ---------------------------------------------------------
    const WaferMapManager = {
        create(options) {
            const el = typeof options.container === 'string' ? document.querySelector(options.container) : options.container;
            if (!el) return null;

            ensureGoogleMapsChecked();

            if (typeof L === 'undefined') {
                el.innerHTML = `
                    <div class="wf-map-fallback-box d-flex flex-column align-items-center justify-content-center text-center p-4 h-100">
                        <i class="bi bi-exclamation-triangle-fill fs-3 mb-2" style="color:var(--wafer-brown);"></i>
                        <div class="fw-bold small mb-1">Interactive Map Unavailable</div>
                        <div class="text-muted" style="font-size:0.74rem;max-width:300px;">
                            Map tiles could not be loaded on this connection. You can still search pickup &amp; destination addresses, calculate fares, and join rides normally.
                        </div>
                    </div>`;
                return {
                    map: null,
                    state: { pickup: { lat: Number(options.pickupLat) || DEFAULT_PICKUP.lat, lng: Number(options.pickupLng) || DEFAULT_PICKUP.lng }, dest: { lat: Number(options.destLat) || DEFAULT_DEST.lat, lng: Number(options.destLng) || DEFAULT_DEST.lng }, radiusKm: Number(options.radiusKm) || 1.8 },
                    setPoint: async () => {},
                    setRadiusKm: () => {},
                    resetAutoRadius: () => 1.8,
                    setTapMode: () => {},
                    setSeaterTier: async () => {},
                    setTileLayer: () => {},
                    toggleTracker: () => true,
                    fitRoute: () => {},
                    locateUser: () => {},
                    zoomIn: () => {},
                    zoomOut: () => {},
                    invalidateSize: () => {},
                    renderWayfriends: () => {},
                    setParties: () => {},
                    refreshRouteAndFares: async () => {},
                    destroy: () => {}
                };
            }

            const shell = el.closest('.wafer-leaflet-shell') || el.parentElement;
            function showFallbackBanner(reasonText) {
                if (!shell || shell.querySelector('.wf-map-notice-banner')) return;
                const banner = document.createElement('div');
                banner.className = 'wf-map-notice-banner';
                banner.innerHTML = `
                    <i class="bi bi-shield-exclamation me-1"></i>
                    <span class="flex-grow-1">${escHtml(reasonText)}</span>
                    <button type="button" class="btn-close btn-sm ms-1" style="font-size:0.55rem;" aria-label="Dismiss"></button>`;
                banner.querySelector('button')?.addEventListener('click', () => banner.remove());
                shell.appendChild(banner);
            }

            if (googleMapsState === 'blocked' && googleMapsErrorReason) {
                showFallbackBanner(googleMapsErrorReason);
            }
            const onGmapsStatus = (st, reason) => {
                if (st === 'blocked' && reason) showFallbackBanner(reason);
            };
            mapFailureCallbacks.add(onGmapsStatus);

            const state = {
                pickup: { lat: Number(options.pickupLat) || DEFAULT_PICKUP.lat, lng: Number(options.pickupLng) || DEFAULT_PICKUP.lng, label: options.pickupLabel || DEFAULT_PICKUP.label },
                dest: { lat: Number(options.destLat) || DEFAULT_DEST.lat, lng: Number(options.destLng) || DEFAULT_DEST.lng, label: options.destLabel || DEFAULT_DEST.label },
                radiusKm: Number(options.radiusKm) || 1.8,
                customRadiusLocked: Boolean(options.customRadiusLocked),
                tapMode: 'auto', // 'auto' | 'pickup' | 'dest'
                showWayfriends: true,
                showCarTracker: true,
                showTransitHubs: true,
                parties: Array.isArray(options.parties) ? options.parties : [],
                seaterTier: Number(options.seaterTier) || 4,
                lastRouteCoords: null,
                lastDistanceKm: null,
                lastDurationMins: null
            };

            const isDark = document.documentElement.getAttribute('data-theme') === 'dark';
            const tileLayers = {
                street: L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', { maxZoom: 19, attribution: '&copy; OpenStreetMap' }),
                osmStandard: L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
                    maxZoom: 19,
                    attribution: '&copy; OpenStreetMap'
                }),
                osm: L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{x}/{y}', {
                    maxZoom: 19,
                    attribution: '&copy; Esri'
                }),
                satellite: L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{x}/{y}', {
                    maxZoom: 19,
                    attribution: '&copy; Esri'
                }),
                night: L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', { maxZoom: 19, attribution: '&copy; OpenStreetMap' })
            };

            let activeLayerKey = isDark ? 'night' : 'street';
            const map = L.map(el, {
                center: [state.pickup.lat, state.pickup.lng],
                zoom: 14,
                zoomControl: false,
                attributionControl: false,
                preferCanvas: true,
                tap: true,
                tapTolerance: 15,
                updateWhenIdle: true,
                keepBuffer: 2
            });
            tileLayers[activeLayerKey].addTo(map);
            map.whenReady(() => setTimeout(() => map.invalidateSize({ animate: false }), 150));

            const fallbackOrder = [isDark ? 'night' : 'street', 'osm', 'satellite'];
            let tileErrorCount = 0;
            let allTilesFailedCount = 0;
            Object.keys(tileLayers).forEach(key => {
                tileLayers[key].on('tileload', () => { if (key === activeLayerKey) { tileErrorCount = 0; allTilesFailedCount = 0; } });
                tileLayers[key].on('tileerror', () => {
                    if (key !== activeLayerKey) return;
                    tileErrorCount += 1;
                    allTilesFailedCount += 1;
                    if (allTilesFailedCount >= 24) {
                        showFallbackBanner('Map tile servers are unreachable on this network. Route pins & fare estimates remain active.');
                    }
                    if (tileErrorCount < 4) return;
                    tileErrorCount = 0;
                    const idx = fallbackOrder.indexOf(activeLayerKey);
                    const nextKey = fallbackOrder[(idx + 1) % fallbackOrder.length];
                    if (nextKey && tileLayers[nextKey] && nextKey !== activeLayerKey) {
                        map.removeLayer(tileLayers[activeLayerKey]);
                        activeLayerKey = nextKey;
                        tileLayers[activeLayerKey].addTo(map);
                    }
                });
            });

            // Re-measure the map whenever its box changes (hidden tabs, collapses, modals)
            if (window.ResizeObserver) {
                new ResizeObserver(() => map.invalidateSize({ animate: false })).observe(el);
            }
            window.addEventListener('load', () => map.invalidateSize({ animate: false }));

            // Radius circle around Pickup A
            const radiusCircle = L.circle([state.pickup.lat, state.pickup.lng], {
                radius: state.radiusKm * 1000,
                color: '#823919',
                weight: 2,
                dashArray: '6 6',
                fillColor: '#CA7B42',
                fillOpacity: 0.14
            }).addTo(map);

            // Route polylines (casing + highlight)
            const routeCasing = L.polyline([[state.pickup.lat, state.pickup.lng], [state.dest.lat, state.dest.lng]], {
                color: '#521908',
                weight: 7,
                opacity: 0.35,
                lineCap: 'round'
            }).addTo(map);

            const routeLine = L.polyline([[state.pickup.lat, state.pickup.lng], [state.dest.lat, state.dest.lng]], {
                color: '#D93848',
                weight: 4,
                opacity: 0.92,
                lineCap: 'round'
            }).addTo(map);

            // Layer group for Wayfriends
            const wayfriendLayer = L.layerGroup().addTo(map);
            // Breadcrumb trails (one dotted line per member, colored like their pin)
            const trailLayer = L.layerGroup().addTo(map);
            const wayfTrails = new Map(); // memberKey -> [[lat, lng], ...]

            // User GPS Wafer Icon + Apple-style accuracy halo
            const gpsAccuracy = L.circle([state.pickup.lat, state.pickup.lng], {
                radius: 75,
                color: '#823919',
                weight: 1,
                fillColor: '#CA7B42',
                fillOpacity: 0.16
            }).addTo(map);

            const gpsMarker = L.marker([state.pickup.lat, state.pickup.lng], {
                icon: L.divIcon({
                    className: 'wafer-leaflet-gps-wrap',
                    html: '<div style="width:30px;height:30px;border-radius:50%;background:#FFFDF9;border:2px solid #521908;box-shadow:0 4px 12px rgba(82,25,8,0.28);display:flex;align-items:center;justify-content:center;"><img src="/images/icons/wafer.svg" alt="You" style="width:20px;height:20px;" /></div>',
                    iconSize: [30, 30],
                    iconAnchor: [15, 15]
                }),
                interactive: false,
                zIndexOffset: 300
            }).addTo(map);

            // Draggable Pickup Pin (A)
            const pickupMarker = L.marker([state.pickup.lat, state.pickup.lng], {
                draggable: true,
                zIndexOffset: 600,
                icon: L.divIcon({
                    className: 'wafer-leaflet-pin-wrap',
                    html: '<div class="wafer-leaflet-pin is-pickup"><span>A</span></div>',
                    iconSize: [34, 42],
                    iconAnchor: [17, 38]
                })
            }).addTo(map);
            pickupMarker.bindTooltip('Pickup (Drag me!)', { direction: 'top', offset: [0, -34] });

            // Draggable Destination Pin (B)
            const destMarker = L.marker([state.dest.lat, state.dest.lng], {
                draggable: true,
                zIndexOffset: 600,
                icon: L.divIcon({
                    className: 'wafer-leaflet-pin-wrap',
                    html: '<div class="wafer-leaflet-pin is-dest"><span>B</span></div>',
                    iconSize: [34, 42],
                    iconAnchor: [17, 38]
                })
            }).addTo(map);
            destMarker.bindTooltip('Destination (Drag me!)', { direction: 'top', offset: [0, -34] });

            function recordTrailPoint(memberKey, lat, lng) {
                const pts = wayfTrails.get(memberKey) || [];
                const last = pts[pts.length - 1];
                // Only add a breadcrumb when the member actually moved (> ~3m)
                if (!last || WaferGeo.haversineKm(last[0], last[1], lat, lng) > 0.003) {
                    pts.push([lat, lng]);
                    if (pts.length > WAYF_TRAIL_MAX_POINTS) pts.shift();
                    wayfTrails.set(memberKey, pts);
                }
                return pts;
            }

            function renderWayfriends(parties) {
                state.parties = parties || state.parties;
                wayfriendLayer.clearLayers();
                trailLayer.clearLayers();
                if (!state.showWayfriends) return;

                state.parties.forEach(p => {
                    const lat = Number(p.originLat);
                    const lng = Number(p.originLng);
                    if (!lat || !lng) return;

                    const distKm = WaferGeo.haversineKm(state.pickup.lat, state.pickup.lng, lat, lng);
                    const inRadius = distKm <= state.radiusKm;
                    const distText = distKm < 1 ? `${Math.round(distKm * 1000)}m` : `${distKm.toFixed(1)}km`;

                    const memberKey = p.hostId || p.id || p.hostName || p.hostInitials || 'wayfriend';
                    const color = wayfColorFor(memberKey);

                    const trailPts = recordTrailPoint(String(memberKey), lat, lng);
                    if (trailPts.length >= 2) {
                        L.polyline(trailPts, {
                            color,
                            weight: 3,
                            opacity: inRadius ? 0.85 : 0.45,
                            dashArray: '1 7',
                            lineCap: 'round',
                            interactive: false
                        }).addTo(trailLayer);
                    }

                    const marker = L.marker([lat, lng], {
                        zIndexOffset: inRadius ? 450 : 250,
                        icon: L.divIcon({
                            className: 'wafer-leaflet-wf-wrap',
                            html: wayfMarkerHtml(
                                color,
                                `${inRadius ? 'in-radius' : 'out-radius'} ${p.joined ? 'is-joined' : ''}`,
                                `${escHtml(distText)} &bull; ₱${Math.round(p.splitFare || 50)}`
                            ),
                            iconSize: WAYF_MARKER_SIZE,
                            iconAnchor: WAYF_MARKER_ANCHOR
                        })
                    });

                    marker.on('click', () => {
                        if (typeof options.onPartyMarkerClick === 'function') {
                            options.onPartyMarkerClick(p);
                        } else if (global.showWaferToast) {
                            global.showWaferToast(`${p.hostName} • ${p.destination} (${distText})`);
                        }
                    });

                    marker.addTo(wayfriendLayer);
                });
            }

            async function refreshRouteAndFares() {
                const url = `/api/locations/route?fromLat=${encodeURIComponent(state.pickup.lat)}&fromLon=${encodeURIComponent(state.pickup.lng)}&toLat=${encodeURIComponent(state.dest.lat)}&toLon=${encodeURIComponent(state.dest.lng)}&seaterTier=${encodeURIComponent(state.seaterTier)}`;
                try {
                    const res = await fetch(url);
                    if (res.ok) {
                        const data = await res.json();
                        state.lastRouteCoords = data.coordinates;
                        state.lastDistanceKm = data.distanceKm;
                        state.lastDurationMins = data.durationMinutes;

                        if (Array.isArray(data.coordinates) && data.coordinates.length >= 2) {
                            routeCasing.setLatLngs(data.coordinates);
                            routeLine.setLatLngs(data.coordinates);
                        }

                        if (!state.customRadiusLocked) {
                            state.radiusKm = data.recommendedRadiusKm;
                            radiusCircle.setRadius(state.radiusKm * 1000);
                        }

                        renderWayfriends(state.parties);

                        if (typeof options.onRouteUpdated === 'function') {
                            options.onRouteUpdated({
                                ...data,
                                pickup: state.pickup,
                                dest: state.dest,
                                radiusKm: state.radiusKm,
                                customRadiusLocked: state.customRadiusLocked
                            });
                        }
                        return data;
                    }
                } catch (_) {
                    // Fallback below
                }

                const straightKm = WaferGeo.haversineKm(state.pickup.lat, state.pickup.lng, state.dest.lat, state.dest.lng);
                const roadKm = WaferGeo.estimateRoadKm(straightKm);
                const durationMinutes = WaferGeo.estimateDurationMins(roadKm);
                const fare4 = WaferGeo.calcGrabFare(roadKm, durationMinutes, 4);
                const fare6 = WaferGeo.calcGrabFare(roadKm, durationMinutes, 6);
                const recommendedRadiusKm = fare4.recommendedRadiusKm;

                state.lastDistanceKm = roadKm;
                state.lastDurationMins = durationMinutes;
                state.lastRouteCoords = [[state.pickup.lat, state.pickup.lng], [state.dest.lat, state.dest.lng]];
                routeCasing.setLatLngs(state.lastRouteCoords);
                routeLine.setLatLngs(state.lastRouteCoords);

                if (!state.customRadiusLocked) {
                    state.radiusKm = recommendedRadiusKm;
                    radiusCircle.setRadius(state.radiusKm * 1000);
                }
                renderWayfriends(state.parties);

                const fallback = {
                    source: 'estimate',
                    distanceKm: roadKm,
                    durationMinutes,
                    recommendedRadiusKm,
                    fare4,
                    fare6,
                    pickup: state.pickup,
                    dest: state.dest,
                    radiusKm: state.radiusKm,
                    customRadiusLocked: state.customRadiusLocked
                };
                if (typeof options.onRouteUpdated === 'function') options.onRouteUpdated(fallback);
                return fallback;
            }

            async function setPoint(which, lat, lng, labelOverride, fitMap) {
                const label = labelOverride || await reverseGeocode(lat, lng);
                if (which === 'pickup') {
                    state.pickup = { lat: Number(lat), lng: Number(lng), label };
                    pickupMarker.setLatLng([state.pickup.lat, state.pickup.lng]);
                    radiusCircle.setLatLng([state.pickup.lat, state.pickup.lng]);
                    if (typeof options.onPickupTextChange === 'function') options.onPickupTextChange(state.pickup);
                } else {
                    state.dest = { lat: Number(lat), lng: Number(lng), label };
                    destMarker.setLatLng([state.dest.lat, state.dest.lng]);
                    if (typeof options.onDestTextChange === 'function') options.onDestTextChange(state.dest);
                }

                if (fitMap) {
                    fitRoute();
                }

                await refreshRouteAndFares();
                map.closePopup();
            }

            // Drag listeners for Pin A & Pin B
            pickupMarker.on('drag', (e) => {
                const ll = e.target.getLatLng();
                radiusCircle.setLatLng(ll);
                routeCasing.setLatLngs([[ll.lat, ll.lng], [state.dest.lat, state.dest.lng]]);
                routeLine.setLatLngs([[ll.lat, ll.lng], [state.dest.lat, state.dest.lng]]);
            });

            pickupMarker.on('dragend', async (e) => {
                const ll = e.target.getLatLng();
                await setPoint('pickup', ll.lat, ll.lng, null, false);
                if (global.showWaferToast) global.showWaferToast(`Pickup moved to ${state.pickup.label}`);
            });

            destMarker.on('drag', (e) => {
                const ll = e.target.getLatLng();
                routeCasing.setLatLngs([[state.pickup.lat, state.pickup.lng], [ll.lat, ll.lng]]);
                routeLine.setLatLngs([[state.pickup.lat, state.pickup.lng], [ll.lat, ll.lng]]);
            });

            destMarker.on('dragend', async (e) => {
                const ll = e.target.getLatLng();
                await setPoint('dest', ll.lat, ll.lng, null, false);
                if (global.showWaferToast) global.showWaferToast(`Destination moved to ${state.dest.label}`);
            });

            // Click anywhere on map to edit Pickup or Destination
            global.__waferActiveMapPick = (which, lat, lng, label) => {
                setPoint(which, lat, lng, label || null, false);
                if (global.showWaferToast) {
                    global.showWaferToast(which === 'pickup' ? 'Pickup point updated on map' : 'Destination point updated on map');
                }
            };

            map.on('click', async (e) => {
                const { lat, lng } = e.latlng;
                if (state.tapMode === 'pickup') {
                    await setPoint('pickup', lat, lng, null, false);
                    return;
                }
                if (state.tapMode === 'dest') {
                    await setPoint('dest', lat, lng, null, false);
                    return;
                }

                const popup = L.popup({ closeButton: true, className: 'wafer-glass-popup' })
                    .setLatLng([lat, lng])
                    .setContent(`<div class="wafer-map-popup"><div class="small fw-semibold text-muted mb-1">Looking up street...</div></div>`)
                    .openOn(map);

                const addr = await reverseGeocode(lat, lng);
                const safeAddr = escHtml(addr);
                popup.setContent(`
                    <div class="wafer-map-popup">
                        <div class="fw-bold small mb-2" style="max-width:200px;">${safeAddr}</div>
                        <div class="d-flex gap-1">
                            <button type="button" class="btn btn-sm btn-wafer-dark rounded-pill px-2 py-1" style="font-size:0.7rem;"
                                    onclick="window.__waferActiveMapPick('pickup', ${lat}, ${lng}, '${safeAddr}')">
                                Set Pickup (A)
                            </button>
                            <button type="button" class="btn btn-sm btn-wafer-accent rounded-pill px-2 py-1" style="font-size:0.7rem;"
                                    onclick="window.__waferActiveMapPick('dest', ${lat}, ${lng}, '${safeAddr}')">
                                Set Dest (B)
                            </button>
                        </div>
                    </div>
                `);
            });

            function fitRoute() {
                const bounds = L.latLngBounds(
                    [state.pickup.lat, state.pickup.lng],
                    [state.dest.lat, state.dest.lng]
                );
                map.fitBounds(bounds.pad(0.28), { animate: true });
            }

            function locateUser() {
                const updateGps = (lat, lng, msg) => {
                    gpsMarker.setLatLng([lat, lng]);
                    gpsAccuracy.setLatLng([lat, lng]);
                    map.flyTo([lat, lng], 15, { duration: 0.7 });
                    if (msg && global.showWaferToast) global.showWaferToast(msg);
                };

                if (!navigator.geolocation) {
                    updateGps(state.pickup.lat, state.pickup.lng, 'Centered on pickup tracker');
                    return;
                }

                navigator.geolocation.getCurrentPosition(
                    pos => updateGps(pos.coords.latitude, pos.coords.longitude, 'GPS tracker locked on your position'),
                    () => updateGps(state.pickup.lat, state.pickup.lng, 'Centered on current pickup pin'),
                    { enableHighAccuracy: true, timeout: 4000 }
                );
            }

            // Watch device GPS when permitted
            let watchId = null;
            if (navigator.geolocation) {
                try {
                    watchId = navigator.geolocation.watchPosition(
                        pos => {
                            gpsMarker.setLatLng([pos.coords.latitude, pos.coords.longitude]);
                            gpsAccuracy.setLatLng([pos.coords.latitude, pos.coords.longitude]);
                        },
                        () => {},
                        { enableHighAccuracy: false, maximumAge: 15000 }
                    );
                } catch (_) {
                    // Ignore geolocation errors
                }
            }

            function setTileLayer(key) {
                if (!tileLayers[key] || key === activeLayerKey) return;
                map.removeLayer(tileLayers[activeLayerKey]);
                activeLayerKey = key;
                tileLayers[activeLayerKey].addTo(map);
            }

            function setRadiusKm(km, locked) {
                state.radiusKm = Math.max(0.5, Math.min(25, Number(km) || 1.5));
                if (typeof locked === 'boolean') state.customRadiusLocked = locked;
                radiusCircle.setRadius(state.radiusKm * 1000);
                renderWayfriends(state.parties);
            }

            function resetAutoRadius() {
                state.customRadiusLocked = false;
                const tripKm = state.lastDistanceKm || WaferGeo.estimateRoadKm(WaferGeo.haversineKm(state.pickup.lat, state.pickup.lng, state.dest.lat, state.dest.lng));
                state.radiusKm = WaferGeo.calcDefaultRadiusKm(tripKm);
                radiusCircle.setRadius(state.radiusKm * 1000);
                renderWayfriends(state.parties);
                return state.radiusKm;
            }

            function toggleTracker(kind) {
                if (kind === 'wayfriends') {
                    state.showWayfriends = !state.showWayfriends;
                    renderWayfriends(state.parties);
                    return state.showWayfriends;
                }
                return true;
            }

            let resizeTimer = null;
            const scheduleInvalidate = () => {
                if (resizeTimer) clearTimeout(resizeTimer);
                resizeTimer = setTimeout(() => map.invalidateSize({ animate: false }), 140);
            };
            let resizeObserver = null;
            if (typeof ResizeObserver !== 'undefined') {
                resizeObserver = new ResizeObserver(scheduleInvalidate);
                resizeObserver.observe(el);
            }
            window.addEventListener('orientationchange', scheduleInvalidate);
            document.addEventListener('visibilitychange', () => {
                if (!document.hidden) scheduleInvalidate();
            });
            window.addEventListener('orientationchange', scheduleInvalidate);

            function destroy() {
                mapFailureCallbacks.delete(onGmapsStatus);
                if (watchId !== null && navigator.geolocation) {
                    navigator.geolocation.clearWatch(watchId);
                }
                if (resizeObserver) resizeObserver.disconnect();
                window.removeEventListener('orientationchange', scheduleInvalidate);
                if (resizeTimer) clearTimeout(resizeTimer);
                map.remove();
            }

            // Initial render
            renderWayfriends(state.parties);
            fitRoute();
            refreshRouteAndFares();

            return {
                map,
                state,
                setPoint,
                setRadiusKm,
                resetAutoRadius,
                setTapMode(mode) { state.tapMode = mode; },
                setSeaterTier(tier) {
                    state.seaterTier = Number(tier) === 6 ? 6 : 4;
                    return refreshRouteAndFares();
                },
                setTileLayer,
                toggleTracker,
                fitRoute,
                locateUser,
                zoomIn() { map.zoomIn(); },
                zoomOut() { map.zoomOut(); },
                invalidateSize() { setTimeout(() => map.invalidateSize(), 180); },
                renderWayfriends,
                setParties: renderWayfriends,
                refreshRouteAndFares,
                destroy
            };
        }
    };

    global.WaferGeo = WaferGeo;
    global.WaferAutocomplete = WaferAutocomplete;
    global.WaferMapManager = WaferMapManager;
})(window);
