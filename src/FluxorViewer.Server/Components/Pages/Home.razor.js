// UI-13: the Feature picked for each Host app, kept in localStorage so it outlives the Viewer tab and the Viewer.
const key = "fluxorViewer.featurePicks";

// The stored picks as { appName: featureName }; none when storage is blocked or holds something else.
export function loadFeaturePicks() {
    try {
        const stored = JSON.parse(localStorage.getItem(key) ?? "{}");
        if (typeof stored !== "object" || stored === null || Array.isArray(stored))
            return {};
        return Object.fromEntries(Object.entries(stored).filter(([, feature]) => typeof feature === "string"));
    } catch {
        return {};
    }
}

// Stores one Host app's pick, leaving the others; quietly does nothing when storage is blocked or full.
export function saveFeaturePick(appName, featureName) {
    try {
        localStorage.setItem(key, JSON.stringify({ ...loadFeaturePicks(), [appName]: featureName }));
    } catch {
        // The pick is still kept in memory for this Viewer tab.
    }
}

// UI-14: the Action list's width, set by dragging the handle on its border and kept in localStorage. The CSS keeps the
// width within its limits (.action-list-column in Styles/app.css), so what's stored is only the developer's preference.
const widthKey = "fluxorViewer.actionListWidth";
const widthVariable = "--action-list-width";
const handleSelector = ".action-list-resizer";
let resizing = false;

// Applies the stored width and lets the handle resize the Action list. The listeners sit on the document, so they work
// for every handle the page renders; the module outlives the page, so they're added once.
export function startActionListResizing() {
    const stored = Number(readStoredWidth());
    if (Number.isFinite(stored) && stored > 0)
        setWidth(stored);
    if (resizing)
        return;
    resizing = true;
    document.addEventListener("pointerdown", startDrag);
    document.addEventListener("dblclick", resetWidth);
}

function startDrag(event) {
    const handle = event.target.closest?.(handleSelector);
    if (!handle || event.button !== 0)
        return;
    // Stops the drag selecting text, and keeps the moves coming when the pointer leaves the thin handle.
    event.preventDefault();
    handle.setPointerCapture(event.pointerId);
    const column = handle.parentElement;
    const startX = event.clientX;
    const startWidth = column.getBoundingClientRect().width;
    document.documentElement.style.cursor = "col-resize";

    const move = moveEvent => setWidth(startWidth + moveEvent.clientX - startX);
    const end = () => {
        handle.removeEventListener("pointermove", move);
        handle.removeEventListener("pointerup", end);
        handle.removeEventListener("pointercancel", end);
        document.documentElement.style.removeProperty("cursor");
        // Dragging past a limit only moves the width as far as the CSS allows, so the width shown is the one kept.
        const width = Math.round(column.getBoundingClientRect().width);
        setWidth(width);
        storeWidth(String(width));
    };
    handle.addEventListener("pointermove", move);
    handle.addEventListener("pointerup", end);
    handle.addEventListener("pointercancel", end);
}

function resetWidth(event) {
    if (!event.target.closest?.(handleSelector))
        return;
    document.documentElement.style.removeProperty(widthVariable);
    storeWidth(null);
}

function setWidth(pixels) {
    document.documentElement.style.setProperty(widthVariable, `${pixels}px`);
}

// None when storage is blocked; the width then lasts until the Viewer tab closes or reloads.
function readStoredWidth() {
    try {
        return localStorage.getItem(widthKey);
    } catch {
        return null;
    }
}

// Removes the stored width when given null; quietly does nothing when storage is blocked or full.
function storeWidth(value) {
    try {
        if (value === null)
            localStorage.removeItem(widthKey);
        else
            localStorage.setItem(widthKey, value);
    } catch {
        // The width set on the page still applies.
    }
}
