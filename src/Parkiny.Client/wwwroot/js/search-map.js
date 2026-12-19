// Search map of « Trouver une place » (004 US1, FR-001, FR-002; research.md R5): Leaflet from
// wwwroot/lib/leaflet (no CDN), OpenStreetMap tiles, no geocoding. The Driver clicks the map to choose the
// place (or asks for their position); the radius circle and one pin per result follow. Pins are SVG in the
// app's colours: primary for parkings with free spaces, grey for « Complet ».

const TUNIS = [36.8065, 10.1815];
const TUNIS_ZOOM = 12;

const PLACE_SVG =
    '<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 22 22" aria-hidden="true">' +
    '<circle cx="11" cy="11" r="8" fill="#171A1F" stroke="#fff" stroke-width="3"/></svg>';

function pinSvg(color) {
    return '<svg xmlns="http://www.w3.org/2000/svg" width="30" height="40" viewBox="0 0 32 42" aria-hidden="true">' +
        '<path d="M16 1C7.7 1 1 7.6 1 15.8 1 27 16 41 16 41s15-14 15-25.2C31 7.6 24.3 1 16 1z" fill="' + color + '" stroke="#fff" stroke-width="2"/>' +
        '<circle cx="16" cy="15.5" r="5.5" fill="#fff"/></svg>';
}

/**
 * Creates the map in `element`; `dotNet` receives `OnPlaceChosenJs(lat, lng)`, `OnResultChosenJs(id)` and
 * `OnLocateFailedJs()`. Returns an object with `setPlace`, `setResults`, `invalidate`, `locate` and `dispose`, or null
 * when Leaflet is not available (the list still works, spec US1 scenario 8).
 */
export function create(element, dotNet, lat, lng, radiusKm, attribution) {
    const L = globalThis.L;
    if (!element || !L || typeof L.Map !== "function") {
        return null;
    }

    try {
        const hasPlace = lat !== null && lng !== null;
        const map = new L.Map(element, { center: hasPlace ? [lat, lng] : TUNIS, zoom: TUNIS_ZOOM });
        new L.TileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">' + escapeHtml(attribution) + "</a>",
        }).addTo(map);

        const placeIcon = new L.DivIcon({ html: PLACE_SVG, className: "search-place", iconSize: [22, 22], iconAnchor: [11, 11] });
        const freeIcon = new L.DivIcon({ html: pinSvg("#3FBFAA"), className: "search-pin", iconSize: [30, 40], iconAnchor: [15, 39] });
        const fullIcon = new L.DivIcon({ html: pinSvg("#9AA2AF"), className: "search-pin full", iconSize: [30, 40], iconAnchor: [15, 39] });

        let place = null;
        let circle = null;
        let radius = radiusKm;
        const pins = new L.LayerGroup().addTo(map);

        const showPlace = (newLat, newLng, fit) => {
            if (newLat === null || newLng === null) {
                return;
            }
            const latLng = [newLat, newLng];
            if (place) {
                place.setLatLng(latLng);
                circle.setLatLng(latLng);
                circle.setRadius(radius * 1000);
            } else {
                place = new L.Marker(latLng, { icon: placeIcon, keyboard: false, interactive: false }).addTo(map);
                circle = new L.Circle(latLng, { radius: radius * 1000, color: "#3FBFAA", weight: 1.5, fillOpacity: 0.06 }).addTo(map);
            }
            if (fit) {
                map.fitBounds(circle.getBounds(), { padding: [12, 12] });
            }
        };

        showPlace(lat, lng, hasPlace);

        map.on("click", (e) => {
            const chosenLat = round(e.latlng.lat);
            const chosenLng = round(e.latlng.lng);
            showPlace(chosenLat, chosenLng, false);
            dotNet.invokeMethodAsync("OnPlaceChosenJs", chosenLat, chosenLng);
        });

        setTimeout(() => map.invalidateSize(), 0);

        return {
            setPlace(newLat, newLng, newRadiusKm) {
                radius = newRadiusKm;
                showPlace(newLat, newLng, true);
            },
            invalidate() {
                map.invalidateSize();
            },
            setResults(results) {
                pins.clearLayers();
                for (const r of results ?? []) {
                    const marker = new L.Marker([r.lat, r.lng], { icon: r.full ? fullIcon : freeIcon, title: r.label, keyboard: true });
                    marker.on("click", () => dotNet.invokeMethodAsync("OnResultChosenJs", r.id));
                    pins.addLayer(marker);
                }
                setTimeout(() => map.invalidateSize(), 0); // the map's column changes size when results appear
            },
            locate() {
                if (!navigator.geolocation) {
                    dotNet.invokeMethodAsync("OnLocateFailedJs");
                    return;
                }
                navigator.geolocation.getCurrentPosition(
                    (position) => {
                        const posLat = round(position.coords.latitude);
                        const posLng = round(position.coords.longitude);
                        showPlace(posLat, posLng, true);
                        dotNet.invokeMethodAsync("OnPlaceChosenJs", posLat, posLng);
                    },
                    () => dotNet.invokeMethodAsync("OnLocateFailedJs"),
                    { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 });
            },
            dispose() {
                map.remove();
            },
        };
    } catch (error) {
        console.error("search-map: Leaflet failed", error);
        return null;
    }
}

/** The browser's position without a map (the map could not load): same callbacks. */
export function locateOnly(dotNet) {
    if (!navigator.geolocation) {
        dotNet.invokeMethodAsync("OnLocateFailedJs");
        return;
    }
    navigator.geolocation.getCurrentPosition(
        (position) => dotNet.invokeMethodAsync("OnPlaceChosenJs", round(position.coords.latitude), round(position.coords.longitude)),
        () => dotNet.invokeMethodAsync("OnLocateFailedJs"),
        { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 });
}

function round(value) {
    return Math.round(value * 1e6) / 1e6;
}

function escapeHtml(text) {
    const div = document.createElement("div");
    div.textContent = text ?? "";
    return div.innerHTML;
}
