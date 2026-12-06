/* Run with Node and Playwright installed: node tests/localization.cjs */
const { strict: assert } = require("node:assert");
const { chromium } = require("playwright");
const { join } = require("node:path");
const { pathToFileURL } = require("node:url");

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ viewport: { width: 1100, height: 760 }, reducedMotion: "reduce" });
    const errors = [];
    page.on("pageerror", e => errors.push(e.message));
    await page.addInitScript(() => {
      window.qmMessages = [];
      window.chrome ??= {};
      window.chrome.webview = {
        postMessage(message) { window.qmMessages.push(message); },
        addEventListener(_, receive) { window.qmReceive = receive; }
      };
    });
    await page.goto(pathToFileURL(join(__dirname, "../src/quietmix.html")).href);
    await page.waitForFunction(() => typeof window.qmReceive === "function", { }, { timeout: 4000 });
    const base = {
      language: "ru", mode: "cap", colors: { bg: "#f3f5fa" }, apps: [
        { id: "spotify", name: "Spotify", volume: 37, rule: -1, on: true }
      ], devices: ["Default microphone"], device: 0, profile: 0, value: 100, threshold: -38,
      meter: 30, tourSeen: true, running: true, status: "Готов к запуску", action: "Пауза",
      shortcut: "", calInfo: "", glass: true, peakGuard: true
    };
    const snapshot = config => page.evaluate(data => window.qmReceive({ data }), config);
    const message = () => page.evaluate(() => window.qmMessages.at(-1));
    const text = sel => page.locator(sel).textContent();
    const attr = (sel, key) => page.locator(sel).getAttribute(key);
    await snapshot(base);
    await snapshot({ startup: true });
    assert.equal(await attr("html", "lang"), "ru");
    assert.equal(await text("#primary"), "Пауза");

    await page.locator("#languageToggle").click();
    assert.deepEqual(await message(), { cmd: "language", value: "en" });
    const english = { ...base, language: "en", status: "Auto-limit is on.", action: "Pause" };
    await snapshot(english);
    assert.equal(await attr("html", "lang"), "en");
    assert.equal(await text("[data-mode=cap]"), "Auto-limit");
    assert.equal(await text("#presets button:last-child"), "Unlimited");
    assert.equal(await attr(".per", "data-caption"), "Cap");
    assert.equal(await attr(".pinAction", "title"), "Pin source");
    assert.equal(await text("#peakToggle"), "Spike protection · on");
    await page.locator("#more").click();
    assert.equal(await attr("#more", "aria-label"), "Collapse");

    const voice = { ...english, mode: "voice", readout: "−23", micCheck: {
      active: true, db: -23, phase: "speech", remaining: 25, seconds: 6
    } };
    await snapshot(voice);
    await page.locator("#micCheckOpen").click();
    await snapshot(voice);
    assert.equal(await text("#micCheckHeading"), "Mic test");
    assert.equal(await text("#micCheckResult"), "Speech detected");
    assert.equal(await attr("#micCheckLevel", "aria-label"), "Microphone level");
    assert.equal(await text("#micCheckDb"), "-23 dB");
    await page.locator("#micCheckClose").click();
    await page.locator("#tourHelp").click();
    assert.equal(await text("#tourHeading"), "Choose a mode");
    assert.equal(await text("#tourCount"), "Step 1 of 4");
    await page.locator("#tourSkip").click();

    if (process.env.QUIETMIX_SCREENSHOT) await page.screenshot({ path: process.env.QUIETMIX_SCREENSHOT });
    await page.locator("#languageToggle").click();
    assert.deepEqual(await message(), { cmd: "language", value: "ru" });
    await snapshot(base);
    assert.equal(await attr("html", "lang"), "ru");
    assert.equal(await text("#presets button:last-child"), "Без лимита");
    assert.equal(await attr(".pinAction", "title"), "Закрепить источник");

    await page.reload();
    await page.waitForFunction(() => typeof window.qmReceive === "function", { }, { timeout: 4000 });
    await snapshot(english);
    await snapshot({ startup: true });
    assert.equal(await attr("html", "lang"), "en");
    assert.equal(await text("#languageToggle"), "RU");
    assert.equal(await text("#presets button:last-child"), "Unlimited");
    assert.deepEqual(errors, []);
    console.log("QuietMix locale smoke: RU → EN → RU, English startup, dynamic controls, mic dialog, and tour passed.");
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
