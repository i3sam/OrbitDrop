// The site's winter look: a light snowfall, snow on the header, and a snowy hill above the footer. It shows by itself
// from December to the end of February and is gone in March. "Snow off" in the footer stops the falling snow (kept in
// this browser); with "reduce motion" nothing falls. Nothing here blocks a click or loads anything else.
(() => {
  "use strict";
  const month = new Date().getMonth(); // 11, 0, 1: December, January, February
  if (![11, 0, 1].includes(month)) return;
  const root = document.documentElement;
  root.classList.add("winter");

  // ------------------------------------------------------------------ snow lying on the header
  const pill = document.querySelector(".nav-pill");
  if (pill) {
    const cap = document.createElement("span");
    cap.className = "snow-cap";
    cap.setAttribute("aria-hidden", "true");
    pill.append(cap);
  }

  // ------------------------------------------------------------------ the hill above the footer
  const footer = document.querySelector(".footer");
  const pine = (x, y, s) => `<g transform="translate(${x} ${y}) scale(${s})"><path class="w-trunk" d="M-3 0h6v10h-6z"/><path class="w-pine" d="M0-62 17-36H9l14 20H13L27 2H-27L-13-16h-10l14-20h-8z"/><path class="w-tip" d="M0-62 9-48 4-45 0-49-4-45-9-48z"/></g>`;
  if (footer) {
    const hill = document.createElement("div");
    hill.className = "snow-hill";
    hill.setAttribute("aria-hidden", "true");
    hill.innerHTML = `<svg viewBox="0 0 1440 170" preserveAspectRatio="xMidYMax slice">
      <path class="w-far" d="M0 104C170 62 330 72 520 98S890 58 1080 74s260 30 360 8v88H0z"/>
      ${pine(118, 88, 0.72)}${pine(168, 82, 0.95)}${pine(1010, 70, 0.7)}${pine(1172, 84, 0.85)}${pine(1226, 90, 1.1)}${pine(1284, 92, 0.75)}
      <path class="w-near" d="M0 128c210-34 420-26 640 2s470 16 800-14v54H0z"/>
      ${pine(560, 126, 0.62)}${pine(598, 130, 0.86)}
      <g transform="translate(870 132)"><circle class="w-ball" cx="0" cy="-15" r="17"/><circle class="w-ball" cx="0" cy="-41" r="11.5"/><circle class="w-coal" cx="-4" cy="-44" r="1.5"/><circle class="w-coal" cx="4" cy="-44" r="1.5"/><circle class="w-coal" cx="0" cy="-20" r="1.5"/><circle class="w-coal" cx="0" cy="-12" r="1.5"/><path class="w-nose" d="M0-41.5 11-39.5 0-38z"/><path class="w-scarf" d="M-10.5-33c7 4 14 4 21 0v5c-2 1-4 2-6 2.5l2 9h-6l-1-8c-4 0-7-1-10-3z"/></g>
    </svg>`;
    footer.before(hill);
  }

  // ------------------------------------------------------------------ the falling snow
  const calm = matchMedia("(prefers-reduced-motion: reduce)").matches;
  if (calm) return;
  let off = false;
  try { off = localStorage.getItem("snow") === "off"; } catch { /* private window: always on */ }

  const canvas = document.createElement("canvas");
  canvas.className = "snowfall";
  canvas.setAttribute("aria-hidden", "true");
  document.body.append(canvas);
  const ctx = canvas.getContext("2d");
  const dark = matchMedia("(prefers-color-scheme: dark)");
  let w = 0, h = 0, flakes = [], frame = 0, last = 0;

  const make = (anywhere) => ({
    x: Math.random() * w, y: anywhere ? Math.random() * h : -8,
    r: 1.2 + Math.random() * 2.6, speed: 16 + Math.random() * 26, sway: 8 + Math.random() * 16, phase: Math.random() * 6.28,
  });
  const size = () => {
    const k = Math.min(devicePixelRatio || 1, 2);
    w = innerWidth; h = innerHeight;
    canvas.width = w * k; canvas.height = h * k;
    ctx.setTransform(k, 0, 0, k, 0, 0);
    const count = w < 700 ? 26 : 58;
    while (flakes.length < count) flakes.push(make(true));
    flakes.length = count;
  };
  const draw = (now) => {
    const dt = Math.min(0.05, (now - last) / 1000 || 0);
    last = now;
    ctx.clearRect(0, 0, w, h);
    ctx.fillStyle = dark.matches ? "rgba(255,255,255,.62)" : "rgba(122,158,200,.5)";
    for (const f of flakes) {
      f.y += f.speed * dt; f.phase += dt * 0.7;
      if (f.y > h + 8) Object.assign(f, make(false));
      ctx.beginPath();
      ctx.arc(f.x + Math.sin(f.phase) * f.sway, f.y, f.r, 0, 6.2832);
      ctx.fill();
    }
    frame = requestAnimationFrame(draw);
  };
  const run = () => {
    cancelAnimationFrame(frame);
    canvas.hidden = off;
    if (off || document.hidden) return;
    last = performance.now();
    frame = requestAnimationFrame(draw);
  };
  addEventListener("resize", size, { passive: true });
  document.addEventListener("visibilitychange", run);

  const links = document.querySelector(".footer nav");
  if (links) {
    const toggle = document.createElement("button");
    toggle.type = "button";
    toggle.className = "snow-toggle";
    const label = () => { toggle.textContent = off ? "Snow on" : "Snow off"; };
    label();
    toggle.addEventListener("click", () => {
      off = !off;
      try { localStorage.setItem("snow", off ? "off" : "on"); } catch { /* not kept */ }
      label(); run();
    });
    links.append(toggle);
  }
  size(); run();
})();
