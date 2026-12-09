// Map pin for a parking's location (002 research.md B11, FR-001): Leaflet with OpenStreetMap tiles, no
// geocoding. The Owner clicks the map or drags the pin; each new position is sent to .NET. The global `L`
// comes from wwwroot/lib/leaflet (index.html). Only the class API shared by Leaflet 1.9 and 2.0 is used
// (new L.Map, L.TileLayer, L.Marker, L.DivIcon), so either version works.

const TUNISIA = [34.0, 9.5];
const TUNISIA_ZOOM = 6;
const PIN_ZOOM = 16;

// The pin is drawn in SVG with the primary color (design.md), so Leaflet's marker images are not needed.
const PIN_SVG =
    '<svg xmlns="http://www.w3.org/2000/svg" width="32" height="42" viewBox="0 0 32 42" aria-hidden="true">' +
    '<path d="M16 1C7.7 1 1 7.6 1 15.8 1 27 16 41 16 41s15-14 15-25.2C31 7.6 24.3 1 16 1z" fill="#2448C9" stroke="#fff" stroke-width="2"/>' +
    '<circle cx="16" cy="15.5" r="5.5" fill="#fff"/></svg>';

/**
 * Creates the map in `element`. `lat`/`lng` are the saved location or null; `attribution` is the
 * localized OpenStreetMap credit; `dotNet` receives `OnPinMoved(lat, lng)`. Returns an object with
 * `setPin(lat, lng)` and `dispose()`, or null when Leaflet is not available (the form still saves).
 */
export function create(element, dotNet, lat, lng, attribution) {
    const L = globalThis.L;
    if (!element || !L || typeof L.Map !== "function") {
        return null;
    }

    try {
        const hasPin = lat !== null && lng !== null;
        const map = new L.Map(element, {
            center: hasPin ? [lat, lng] : TUNISIA,
            zoom: hasPin ? PIN_ZOOM : TUNISIA_ZOOM,
        });
        new L.TileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">' + escapeHtml(attribution) + "</a>",
        }).addTo(map);

        const icon = new L.DivIcon({ html: PIN_SVG, className: "map-pin", iconSize: [32, 42], iconAnchor: [16, 41] });
        let marker = null;

        const report = (latLng) => dotNet.invokeMethodAsync("OnPinMoved", round(latLng.lat), round(latLng.lng));

        const place = (latLng) => {
            if (marker) {
                marker.setLatLng(latLng);
            } else {
                marker = new L.Marker(latLng, { icon, draggable: true, keyboard: true }).addTo(map);
                marker.on("dragend", () => report(marker.getLatLng()));
            }
        };

        if (hasPin) {
            place([lat, lng]);
        }

        map.on("click", (e) => {
            place(e.latlng);
            report(e.latlng);
        });

        // The map is created before the page has its final size: measure again once laid out.
        setTimeout(() => map.invalidateSize(), 0);

        return {
            setPin(newLat, newLng) {
                if (newLat === null || newLng === null) {
                    if (marker) {
                        marker.remove();
                        marker = null;
                    }
                    return;
                }
                place([newLat, newLng]);
                map.setView([newLat, newLng], Math.max(map.getZoom(), PIN_ZOOM));
            },
            dispose() {
                map.remove();
            },
        };
    } catch (error) {
        console.error("map-picker: Leaflet failed", error);
        return null;
    }
}

// Same precision as the database column, decimal(9,6).
function round(value) {
    return Math.round(value * 1e6) / 1e6;
}

function escapeHtml(text) {
    const div = document.createElement("div");
    div.textContent = text ?? "";
    return div.innerHTML;
}
