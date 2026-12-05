/* WAFER rides: Leaflet helpers shared by the lobby, create form and ride room. */
(function () {
    'use strict';

    const METRO_MANILA = [14.5995, 120.9842];
    const COLORS = { start: '#823919', end: '#521908', hub: '#CA7B42', user: '#8C7360' };

    function pinIcon(color, text) {
        return L.divIcon({
            className: '',
            html: '<div class="wafer-pin" style="background:' + color + '"><span>' + text + '</span></div>',
            iconSize: [26, 26],
            iconAnchor: [13, 26],
            popupAnchor: [0, -24]
        });
    }

    function baseMap(el) {
        const map = L.map(el, { scrollWheelZoom: false }).setView(METRO_MANILA, 12);
        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; OpenStreetMap contributors'
        }).addTo(map);
        return map;
    }

    function readHubs() {
        const el = document.getElementById('wafer-hubs');
        if (!el) return [];
        try { return JSON.parse(el.textContent); } catch { return []; }
    }

    function validPoint(lat, lng) {
        return Number.isFinite(lat) && Number.isFinite(lng) && !(lat === 0 && lng === 0);
    }

    /** OSRM route lookup. Resolves to { geometry, km, minutes } or rejects. */
    function osrmRoute(from, to, withGeometry) {
        const url = 'https://router.project-osrm.org/route/v1/driving/' +
            from.lng + ',' + from.lat + ';' + to.lng + ',' + to.lat +
            '?overview=' + (withGeometry ? 'full&geometries=geojson' : 'false');
        return fetch(url)
            .then(function (r) { if (!r.ok) throw new Error('OSRM ' + r.status); return r.json(); })
            .then(function (d) {
                if (!d.routes || !d.routes.length) throw new Error('No route');
                const r = d.routes[0];
                return { geometry: r.geometry, km: r.distance / 1000, minutes: r.duration / 60 };
            });
    }

    /**
     * Point picker: text input with hub datalist + hidden lat/lng + tap-on-map.
     * Markup contract per point key:
     *   [data-point-label="key"], [data-point-lat="key"], [data-point-lng="key"],
     *   optional buttons [data-pick="key"] and [data-locate="key"].
     */
    function initPicker(cfg) {
        const mapEl = document.getElementById(cfg.mapId);
        if (!mapEl || !window.L) return null;

        const map = baseMap(mapEl);
        const hubs = readHubs();
        const hubByName = new Map(hubs.map(function (h) { return [h.name.toLowerCase(), h]; }));
        const markers = {};
        let active = cfg.points[0].key;

        function field(attr, key) { return document.querySelector('[' + attr + '="' + key + '"]'); }
        function conf(key) { return cfg.points.find(function (p) { return p.key === key; }); }

        function fit() {
            const list = Object.values(markers);
            if (list.length > 1) map.fitBounds(L.featureGroup(list).getBounds().pad(0.3));
            else if (list.length === 1) map.setView(list[0].getLatLng(), 15);
        }

        function place(key, lat, lng) {
            const c = conf(key);
            if (markers[key]) markers[key].setLatLng([lat, lng]);
            else markers[key] = L.marker([lat, lng], { icon: pinIcon(c.color, c.text) }).addTo(map);
        }

        function setPoint(key, lat, lng, label, shouldFit) {
            field('data-point-lat', key).value = lat.toFixed(6);
            field('data-point-lng', key).value = lng.toFixed(6);
            if (label !== undefined) field('data-point-label', key).value = label;
            place(key, lat, lng);
            if (shouldFit !== false) fit();
            if (cfg.onChange) cfg.onChange();
        }

        function clearPoint(key) {
            field('data-point-lat', key).value = '';
            field('data-point-lng', key).value = '';
            if (markers[key]) { map.removeLayer(markers[key]); delete markers[key]; }
            if (cfg.onChange) cfg.onChange();
        }

        function setActive(key) {
            active = key;
            document.querySelectorAll('[data-pick]').forEach(function (b) {
                b.classList.toggle('is-active', b.getAttribute('data-pick') === key);
            });
        }

        hubs.forEach(function (h) {
            L.circleMarker([h.lat, h.lng], {
                radius: 6, color: '#823919', weight: 2, fillColor: '#F3E0C2', fillOpacity: 1
            }).addTo(map)
                .bindTooltip(h.name + ' (' + h.tier + ')')
                .on('click', function () { setPoint(active, h.lat, h.lng, h.name); });
        });

        map.on('click', function (e) {
            const input = field('data-point-label', active);
            const keepLabel = input.value && !hubByName.has(input.value.toLowerCase()) && input.value !== 'Pinned location';
            setPoint(active, e.latlng.lat, e.latlng.lng, keepLabel ? undefined : 'Pinned location');
        });

        cfg.points.forEach(function (p) {
            const label = field('data-point-label', p.key);
            const lat = parseFloat(field('data-point-lat', p.key).value);
            const lng = parseFloat(field('data-point-lng', p.key).value);
            if (validPoint(lat, lng)) place(p.key, lat, lng);

            label.addEventListener('input', function () {
                const hub = hubByName.get(label.value.trim().toLowerCase());
                if (hub) setPoint(p.key, hub.lat, hub.lng);
                else if (!label.value.trim() && cfg.clearOnEmpty) clearPoint(p.key);
            });

            const pick = document.querySelector('[data-pick="' + p.key + '"]');
            if (pick) pick.addEventListener('click', function () { setActive(p.key); mapEl.scrollIntoView({ behavior: 'smooth', block: 'center' }); });

            const locate = document.querySelector('[data-locate="' + p.key + '"]');
            if (locate) locate.addEventListener('click', function () {
                if (!navigator.geolocation) return;
                navigator.geolocation.getCurrentPosition(function (pos) {
                    setPoint(p.key, pos.coords.latitude, pos.coords.longitude, 'My location');
                });
            });
        });

        setActive(active);
        fit();
        setTimeout(function () { map.invalidateSize(); }, 200);
        return { map: map, setPoint: setPoint };
    }

    /** Ride room map: route, pickup/drop-off, suggested hub and the viewer's own pin. */
    function drawRoute(cfg) {
        const mapEl = document.getElementById(cfg.mapId);
        if (!mapEl || !window.L) return;

        const map = baseMap(mapEl);
        const group = L.featureGroup().addTo(map);

        function add(pt, color, text, title) {
            if (!pt) return;
            L.marker([pt.lat, pt.lng], { icon: pinIcon(color, text) }).addTo(group).bindPopup(title);
        }

        add(cfg.pickup, COLORS.start, 'A', cfg.pickup && cfg.pickup.title);
        add(cfg.dropoff, COLORS.end, 'B', cfg.dropoff && cfg.dropoff.title);
        add(cfg.user, COLORS.user, 'Y', cfg.user && cfg.user.title);
        if (cfg.hub) {
            L.marker([cfg.hub.lat, cfg.hub.lng], { icon: pinIcon(COLORS.hub, 'S') }).addTo(group).bindPopup(cfg.hub.title);
        }

        map.fitBounds(group.getBounds().pad(0.35));

        osrmRoute(cfg.pickup, cfg.dropoff, true)
            .then(function (route) {
                const line = L.geoJSON(route.geometry, { style: { color: '#823919', weight: 5, opacity: 0.85 } }).addTo(map);
                map.fitBounds(L.featureGroup([line, group]).getBounds().pad(0.2));
                if (cfg.onRoute) cfg.onRoute(route);
            })
            .catch(function () {
                L.polyline([[cfg.pickup.lat, cfg.pickup.lng], [cfg.dropoff.lat, cfg.dropoff.lng]],
                    { color: '#823919', weight: 4, dashArray: '8 8' }).addTo(map);
            });

        setTimeout(function () { map.invalidateSize(); }, 200);
    }

    window.WaferRides = { initPicker: initPicker, drawRoute: drawRoute, osrmRoute: osrmRoute, validPoint: validPoint };
})();
