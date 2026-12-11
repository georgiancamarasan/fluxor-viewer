// Usage: node auto-sample.mjs [<sample url>] [--viewer http://localhost:5299] [--app AutoSample]
//
// --app checks another InteractiveAuto Host app reporting under that AppName instead, e.g. the README walked through on a
// fresh `dotnet new blazor --interactivity Auto` app (PK-5).
//
// Checks samples/AutoSample against a running Viewer (MW-8, UI-15): the first visit shows a connected
// AutoSample · Server Session that stays (none from prerendering replaces it); once WebAssembly has downloaded, a reload
// shows a connected AutoSample · WebAssembly Session in its place, which stays when the Server circuit ends. Fails on
// any console error in the sample (e.g. CORS). Exits 0 when every check passes, 1 otherwise.
import { chromium } from "playwright";

const args = process.argv.slice(2);
const option = name => (args.includes(name) ? args[args.indexOf(name) + 1] : null);
const sampleUrl = args.find(a => !a.startsWith("--") && a !== option("--viewer") && a !== option("--app")) ?? "http://localhost:5151";
const viewerUrl = option("--viewer") ?? "http://localhost:5299";
const appName = option("--app") ?? "AutoSample";

const failures = [];
const check = (ok, message) => {
    console.log(`${ok ? "ok  " : "FAIL"} ${message}`);
    if (!ok)
        failures.push(message);
};

/** Waits up to `ms` for `condition` to return something truthy, and returns it (or null on timeout). */
async function until(condition, ms) {
    const end = Date.now() + ms;
    while (Date.now() < end) {
        const result = await condition();
        if (result)
            return result;
        await new Promise(r => setTimeout(r, 250));
    }
    return null;
}

const browser = await chromium.launch();
try {
    // The Viewer, watched in its own page. It shows one Session, labelled "AutoSample · Server · 3f2a · started 14:32".
    const viewer = await browser.newPage();
    await viewer.goto(viewerUrl, { waitUntil: "networkidle" });
    const shown = async () => {
        if (await viewer.locator("[data-test=session-label]").count() === 0)
            return null;
        const label = (await viewer.locator("[data-test=session-label]").textContent()).trim();
        const [app, runtime, shortId] = label.split(" · ");
        const connected = (await viewer.locator("[data-test=status-dot]").getAttribute("data-status")) === "connected";
        return { label, app, runtime, shortId, connected };
    };
    const before = (await shown())?.label;
    const isNew = session => session && session.label !== before;

    // The sample, in a fresh context so WebAssembly isn't cached yet and the first visit runs on a Server circuit.
    const context = await browser.newContext({ ignoreHTTPSErrors: true });
    const sample = await context.newPage();
    const errors = [];
    sample.on("console", m => m.type() === "error" && errors.push(m.text()));
    sample.on("pageerror", e => errors.push(e.message));
    const webAssemblyDownloaded = sample.waitForResponse(r => /dotnet\.native\..*wasm$/.test(new URL(r.url()).pathname), { timeout: 60_000 });

    console.log(`Sample ${sampleUrl}, Viewer ${viewerUrl}`);
    await sample.goto(sampleUrl, { waitUntil: "networkidle" });
    const server = await until(async () => { const s = await shown(); return isNew(s) && s.connected && s.runtime === "Server" ? s : null; }, 15_000);
    check(server?.app === appName, `first visit: a connected ${appName} · Server Session (${server?.label ?? "none"})`);
    await new Promise(r => setTimeout(r, 2_000)); // Give a stray prerender Session time to replace it.
    const first = await shown();
    check(first?.label === server?.label, `first visit: no other Session replaces it (${first?.label ?? "none"})`);

    if (server) {
        await webAssemblyDownloaded;
        await sample.waitForLoadState("networkidle");
        await sample.reload({ waitUntil: "networkidle" });

        const webAssembly = await until(async () => { const s = await shown(); return s?.connected && s.runtime === "WebAssembly" ? s : null; }, 30_000);
        check(webAssembly?.app === appName, `reload: a connected ${appName} · WebAssembly Session replaces it (${webAssembly?.label ?? "none"})`);
        if (webAssembly) {
            await new Promise(r => setTimeout(r, 10_000)); // The Server circuit ends meanwhile; its close is ignored.
            const after = await shown();
            check(after?.label === webAssembly.label && after.connected,
                `reload: the WebAssembly Session stays shown, connected, after the Server circuit ends (${after?.label ?? "none"})`);
        }
    }

    check(errors.length === 0, `no console errors in the sample${errors.length ? `:\n  ${errors.join("\n  ")}` : ""}`);
} finally {
    await browser.close();
}

console.log(failures.length ? `\n${failures.length} check(s) failed.` : "\nAll checks passed.");
process.exit(failures.length ? 1 : 0);
