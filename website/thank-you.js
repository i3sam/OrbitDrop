// /thank-you, after buying the upgrade on the website. Dodo Payments sends the buyer back with
//   ?payment_id=…&status=succeeded&license_key=ODG-…&email=…
// Everything is checked and only ever set as text. The details are then taken out of the address bar, and kept for this
// tab only, so a refresh still shows them.
(() => {
  const $ = (id) => document.getElementById(id);
  const KEY = "od-order";
  const q = new URLSearchParams(location.search);
  let o = null;
  if (q.has("payment_id") || q.has("status")) {
    const pick = (name, rule) => { const v = (q.get(name) || "").trim(); return rule.test(v) ? v : ""; };
    o = {
      id: pick("payment_id", /^[\w-]{4,80}$/),
      status: pick("status", /^[a-z_]{2,40}$/),
      code: (q.get("license_key") || "").split(",").map((c) => c.trim()).find((c) => /^ODG(-[A-Z0-9]{4}){3}$/.test(c)) || "",
      email: pick("email", /^[^\s@<>]{1,100}@[^\s@<>]{1,150}$/),
      at: Date.now(),
    };
    try { sessionStorage.setItem(KEY, JSON.stringify(o)); } catch { /* private window: shown once */ }
    history.replaceState(null, "", location.pathname);
  } else {
    try { o = JSON.parse(sessionStorage.getItem(KEY)); } catch { /* nothing kept */ }
  }
  // Someone who just tipped isn't asked again, and nobody is asked while a payment hasn't gone through.
  let tipped = false;
  try { tipped = sessionStorage.getItem("od-tipped") === "1"; } catch { /* private window */ }
  $("ty-tip").hidden = tipped || Boolean(o && o.status && o.status !== "succeeded");
  if (!o || !(o.id || o.status)) return;

  if (o.status && o.status !== "succeeded") {
    const waiting = /processing|pending|requires/.test(o.status);
    $("ty-title").textContent = waiting ? "Your payment is being checked" : "The payment didn't go through";
    $("ty-lead").textContent = waiting
      ? "This can take a few minutes. You'll get your code by email as soon as it's paid."
      : "No code was made. You can go back to the Pricing page and try again, or pay in the app with your Microsoft account.";
    if (!waiting) { $("ty-steps").hidden = $("ty-late").hidden = true; return; }
  } else {
    $("ty-lead").textContent = o.code
      ? "Your order is complete. Here's your code. It's also on its way to your email."
      : "Your order is complete. Your code is on its way to your email.";
  }
  const row = (id, text) => { if (text) { $(id).textContent = text; $(id + "-row").hidden = false; } };
  row("ty-order", o.id);
  row("ty-email", o.email);
  $("ty-date").textContent = new Date(o.at).toLocaleDateString("en", { day: "numeric", month: "long", year: "numeric" });
  if (o.code) { $("ty-code").textContent = o.code; $("ty-code-box").hidden = false; }
  $("ty-card").hidden = false;

  $("ty-print").addEventListener("click", () => print());
  $("ty-copy").addEventListener("click", async () => {
    try { await navigator.clipboard.writeText(o.code); $("ty-copy").textContent = "Copied"; setTimeout(() => { $("ty-copy").textContent = "Copy code"; }, 2000); }
    catch { getSelection().selectAllChildren($("ty-code")); }
  });
})();
