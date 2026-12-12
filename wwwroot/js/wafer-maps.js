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

        // Calibrated to real Metro Manila GrabCar upfront pricing (~₱280 for ~6.2 km)
        // 4-Seater: Base ₱70 + ₱22/km + ₱2.50/min + ₱20 platform/booking (min ₱110)
        // 6-Seater: Base ₱85 + ₱26/km + ₱3.00/min + ₱20 platform/booking (min ₱135)
        calcGrabFare(roadKm, durationMins, seaterTier, splitWays) {
            const tier = Number(seaterTier) === 6 ? 6 : 4;
            const km = Math.max(0.2, Math.round((Number(roadKm) || 0.2) * 100) / 100);
            const mins = durationMins && durationMins > 0
                ? Math.max(4, Math.round(durationMins))
                : this.estimateDurationMins(km);

            const baseFare = tier === 6 ? 85 : 70;
            const perKm = tier === 6 ? 26 : 22;
            const perMin = tier === 6 ? 3.0 : 2.5;
            const bookingFee = 20;
            const minFare = tier === 6 ? 135 : 110;

            const distanceFee = Math.round(km * perKm);
            const timeFee = Math.round(mins * perMin);
            const total = Math.max(minFare, Math.round(baseFare + distanceFee + timeFee + bookingFee));
            const peakHigh = Math.round(total * 1.18);

            const seats = Math.max(1, Math.min(tier, Number(splitWays) || tier));
            const splitFare = Math.ceil(total / seats);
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
                soloSavings: savings,
                splitSeats: seats,
                recommendedRadiusKm: this.calcDefaultRadiusKm(km)
            };
        }
    };

    function escHtml(str) {
        return String(str || '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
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
            if (!el || typeof L === 'undefined') return null;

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
                street: L.tileLayer('https://{s}.basemaps.cartocdn.com/rastertiles/voyager/{z}/{x}/{y}{r}.png', {
                    maxZoom: 19,
                    attribution: '&copy; OpenStreetMap &copy; CARTO'
                }),
                osm: L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
                    maxZoom: 19,
                    attribution: '&copy; OpenStreetMap contributors'
                }),
                satellite: L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', {
                    maxZoom: 19,
                    attribution: 'Tiles &copy; Esri'
                }),
                night: L.tileLayer('https://{s}.basemaps.cartocdn.com/dark_all/{z}/{x}/{y}{r}.png', {
                    maxZoom: 19,
                    attribution: '&copy; OpenStreetMap &copy; CARTO'
                })
            };

            let activeLayerKey = isDark ? 'night' : 'street';
            const map = L.map(el, {
                center: [state.pickup.lat, state.pickup.lng],
                zoom: 14,
                zoomControl: false,
                attributionControl: false
            });
            tileLayers[activeLayerKey].addTo(map);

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

            // Layer groups for trackers
            const wayfriendLayer = L.layerGroup().addTo(map);
            const transitLayer = L.layerGroup().addTo(map);

            // User GPS blue dot + accuracy halo
            const gpsAccuracy = L.circle([state.pickup.lat, state.pickup.lng], {
                radius: 75,
                color: '#1D74F5',
                weight: 1,
                fillColor: '#1D74F5',
                fillOpacity: 0.14
            }).addTo(map);

            const gpsMarker = L.marker([state.pickup.lat, state.pickup.lng], {
                icon: L.divIcon({
                    className: 'wafer-leaflet-gps-wrap',
                    html: '<div class="wafer-leaflet-gps-dot"></div>',
                    iconSize: [20, 20],
                    iconAnchor: [10, 10]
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

            // Moving Grab Vehicle Tracker
            const carMarker = L.marker([state.pickup.lat, state.pickup.lng], {
                zIndexOffset: 500,
                icon: L.divIcon({
                    className: 'wafer-leaflet-car-wrap',
                    html: '<div class="wafer-leaflet-car"><i class="bi bi-car-front-fill"></i></div>',
                    iconSize: [34, 34],
                    iconAnchor: [17, 17]
                })
            }).addTo(map);
            carMarker.bindTooltip('GrabCar Driver • 3 mins away', { direction: 'top', offset: [0, -16] });

            // Transit & Campus Hub Trackers (Google Maps-style local landmarks)
            const hubs = [
                { name: 'Pureza LRT-2', lat: 14.6016, lng: 121.0052, icon: 'bi-train-front-fill' },
                { name: 'V. Mapa LRT-2', lat: 14.6040, lng: 121.0172, icon: 'bi-train-front-fill' },
                { name: 'PUP Main Gate', lat: 14.5979, lng: 121.0108, icon: 'bi-mortarboard-fill' },
                { name: 'UST España', lat: 14.6098, lng: 120.9893, icon: 'bi-mortarboard-fill' },
                { name: 'SM Sta. Mesa', lat: 14.6042, lng: 121.0191, icon: 'bi-bag-fill' }
            ];
            hubs.forEach(h => {
                const m = L.marker([h.lat, h.lng], {
                    icon: L.divIcon({
                        className: 'wafer-leaflet-hub-wrap',
                        html: `<div class="wafer-leaflet-hub" title="${escHtml(h.name)}"><i class="bi ${h.icon}"></i><span>${escHtml(h.name)}</span></div>`,
                        iconSize: [100, 24],
                        iconAnchor: [14, 12]
                    })
                });
                m.on('click', () => {
                    map.openPopup(
                        `<div class="wafer-map-popup">
                            <div class="fw-bold small mb-1">${escHtml(h.name)}</div>
                            <div class="d-flex gap-1">
                                <button type="button" class="btn btn-sm btn-wafer-dark rounded-pill px-2 py-1" style="font-size:0.7rem;" onclick="window.__waferActiveMapPick('pickup', ${h.lat}, ${h.lng}, '${escHtml(h.name)}')">Set A</button>
                                <button type="button" class="btn btn-sm btn-wafer-accent rounded-pill px-2 py-1" style="font-size:0.7rem;" onclick="window.__waferActiveMapPick('dest', ${h.lat}, ${h.lng}, '${escHtml(h.name)}')">Set B</button>
                            </div>
                        </div>`,
                        [h.lat, h.lng]
                    );
                });
                m.addTo(transitLayer);
            });

            // Smooth car animation along active route
            let carProgress = 0.18;
            const carTimer = setInterval(() => {
                if (!state.showCarTracker) return;
                const pts = state.lastRouteCoords && state.lastRouteCoords.length >= 2
                    ? state.lastRouteCoords
                    : [[state.pickup.lat, state.pickup.lng], [state.dest.lat, state.dest.lng]];
                carProgress += 0.015;
                if (carProgress >= 1) carProgress = 0.05;
                const exactIdx = carProgress * (pts.length - 1);
                const i0 = Math.floor(exactIdx);
                const i1 = Math.min(pts.length - 1, i0 + 1);
                const frac = exactIdx - i0;
                const lat = pts[i0][0] + (pts[i1][0] - pts[i0][0]) * frac;
                const lng = pts[i0][1] + (pts[i1][1] - pts[i0][1]) * frac;
                carMarker.setLatLng([lat, lng]);
            }, 900);

            function renderWayfriends(parties) {
                state.parties = parties || state.parties;
                wayfriendLayer.clearLayers();
                if (!state.showWayfriends) return;

                state.parties.forEach(p => {
                    const lat = Number(p.originLat);
                    const lng = Number(p.originLng);
                    if (!lat || !lng) return;

                    const distKm = WaferGeo.haversineKm(state.pickup.lat, state.pickup.lng, lat, lng);
                    const inRadius = distKm <= state.radiusKm;
                    const distText = distKm < 1 ? `${Math.round(distKm * 1000)}m` : `${distKm.toFixed(1)}km`;

                    const marker = L.marker([lat, lng], {
                        zIndexOffset: inRadius ? 450 : 250,
                        icon: L.divIcon({
                            className: 'wafer-leaflet-wf-wrap',
                            html: `
                                <div class="wafer-leaflet-wf ${inRadius ? 'in-radius' : 'out-radius'} ${p.joined ? 'is-joined' : ''}">
                                    <span class="wf-avatar">${escHtml(p.hostInitials || 'WF')}</span>
                                    <span class="wf-meta">${escHtml(distText)} &bull; ₱${Math.round(p.splitFare || 50)}</span>
                                </div>`,
                            iconSize: [96, 30],
                            iconAnchor: [48, 15]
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
                if (kind === 'car') {
                    state.showCarTracker = !state.showCarTracker;
                    if (state.showCarTracker) carMarker.addTo(map);
                    else map.removeLayer(carMarker);
                    return state.showCarTracker;
                }
                if (kind === 'transit') {
                    state.showTransitHubs = !state.showTransitHubs;
                    if (state.showTransitHubs) transitLayer.addTo(map);
                    else map.removeLayer(transitLayer);
                    return state.showTransitHubs;
                }
                return true;
            }

            function destroy() {
                clearInterval(carTimer);
                if (watchId !== null && navigator.geolocation) {
                    navigator.geolocation.clearWatch(watchId);
                }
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
                refreshRouteAndFares,
                destroy
            };
        }
    };

    global.WaferGeo = WaferGeo;
    global.WaferAutocomplete = WaferAutocomplete;
    global.WaferMapManager = WaferMapManager;
})(window);
