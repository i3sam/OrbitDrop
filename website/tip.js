// "Buy me a coffee" (a tip), on /upgrade and /thank-you. Each [data-tip] box holds the choices and points its button at
// Dodo's checkout. The slider and the box to type in are always there, so nothing on the page moves when someone picks.
//   data-base: cents that come before it (the upgrade's own price), 0 on its own. CHANGE IT WITH THE PRICE.
// It's a pay-what-you-want product that comes with an upgrade code: Dodo doesn't take payments for nothing in return.
// paymentAmount is in dollars ("14.99"), so the currency is fixed to USD. Nothing is ever picked for anyone.
(() => {
  const PRODUCT = "pdt_0NvPPb0zgK0mFMolOvTHm";
  const MIN = 500;
  const STOPS = [0, 5, 10, 15, 20, 25, 30, 40, 50, 60, 75, 100, 150, 200, 300, 500, 1000]; // the slider; the box takes any amount
  const LAST = STOPS.length - 1;
  const WITH = { 5: "coffee", 25: "lunch", 50: "dinner", own: "treat" };
  const WHAT = { 5: "a coffee", 25: "lunch", 50: "dinner", own: "something" };
  const usd = (c) => "$" + (c / 100).toLocaleString("en-US", { minimumFractionDigits: c % 100 ? 2 : 0, maximumFractionDigits: 2 });
  const link = (c) => `https://checkout.dodopayments.com/buy/${PRODUCT}?quantity=1&paymentCurrency=USD&showCurrencySelector=false&paymentAmount=${(c / 100).toFixed(2)}&redirect_url=${encodeURIComponent("https://orbitdrop.essam.biz/thank-you")}`;
  const mark = (on) => { try { on ? sessionStorage.setItem("od-tipped", "1") : sessionStorage.removeItem("od-tipped"); } catch { /* private window */ } };

  document.querySelectorAll("[data-tip]").forEach((box) => {
    const base = Number(box.dataset.base) || 0;
    const go = document.getElementById(box.dataset.tip);
    const plain = { href: go.href, text: go.textContent };
    const radios = [...box.querySelectorAll("input[type=radio]")];
    const input = box.querySelector(".tip-in input"), note = box.querySelector(".tip-type small");
    const glass = box.querySelector(".tip-glass"), slide = glass.querySelector("input"), knob = glass.querySelector(".tip-knob");
    let cents = 0;

    const picked = () => radios.find((r) => r.checked)?.value ?? "0";
    const pick = (value) => radios.forEach((r) => { r.checked = r.value === value; }); // "0" without a "No thanks" = none
    const typed = () => {
      const t = input.value.trim().replace(/^\$/, "").replace(/,/g, "");
      return /^\d{1,7}(\.\d{1,2})?$/.test(t) ? Math.round(Number(t) * 100) : NaN;
    };
    // The knob follows the amount, also between two stops; above the last stop it stays at the end.
    const place = () => {
      const d = cents / 100;
      let i = STOPS.findIndex((v) => v >= d);
      if (i < 0) i = LAST;
      const at = d >= STOPS[LAST] ? LAST : i === 0 ? 0 : i - (STOPS[i] - d) / (STOPS[i] - STOPS[i - 1]);
      slide.value = String(Math.round(at));
      slide.setAttribute("aria-valuetext", usd(cents));
      glass.style.setProperty("--p", String(at / LAST));
      knob.textContent = usd(cents);
    };
    const show = () => {
      const p = picked(), none = p === "0", bad = !none && !(cents >= MIN);
      if (!bad) place();
      note.classList.toggle("bad", bad && input.value.trim() !== "");
      input.setAttribute("aria-invalid", String(bad && input.value.trim() !== ""));
      go.toggleAttribute("data-wait", bad || (none && !base));
      go.href = none ? plain.href : bad ? "#" : link(base + cents);
      go.textContent = none ? plain.text : bad ? "Type an amount" : base ? `Upgrade + ${WITH[p]} for ${usd(base + cents)}` : `Buy me ${WHAT[p]} for ${usd(cents)}`;
    };
    const set = (value, c) => { pick(value); cents = c; input.value = c ? String(c / 100) : ""; show(); };

    radios.forEach((r) => r.addEventListener("change", () => set(r.value, r.value === "own" ? Math.max(cents || 0, MIN) : Number(r.value) * 100)));
    slide.addEventListener("input", () => { const d = STOPS[Number(slide.value)]; set(radios.some((r) => r.value === String(d)) || !d ? String(d) : "own", d * 100); });
    input.addEventListener("input", () => { pick("own"); cents = typed(); show(); });
    input.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); go.click(); } });
    go.addEventListener("click", (e) => {
      if (go.hasAttribute("data-wait")) { e.preventDefault(); if (picked() === "own") { note.classList.add("bad"); input.focus(); } return; }
      mark(picked() !== "0");
    });
    set("0", 0);
  });
})();
