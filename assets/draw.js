// Pencil helpers shared by the sketches, and the small builders for their controls.
window.Sketch = (() => {
  const pt = document.documentElement.lang.startsWith("pt");
  const T = (p, e) => (pt ? p : e);
  let seed = 1;
  const rand = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
  const wobble = a => (rand() - .5) * a;

  // Two slightly different passes of a bent line, like a pencil going over twice. Seeded, so it does not shake on redraw.
  function line(g, x0, y0, x1, y1, color = "#23201b", width = 1.4) {
    seed = 1 + Math.abs(Math.round(x0 * 31 + y0 * 17 + x1 * 7 + y1 * 3));
    g.strokeStyle = color; g.lineWidth = width; g.lineCap = "round";
    for (let pass = 0; pass < 2; pass++) {
      const bend = Math.min(6, Math.hypot(x1 - x0, y1 - y0) * .03);
      g.beginPath(); g.moveTo(x0 + wobble(2), y0 + wobble(2));
      g.quadraticCurveTo((x0 + x1) / 2 + wobble(bend), (y0 + y1) / 2 + wobble(bend), x1 + wobble(2), y1 + wobble(2));
      g.stroke();
    }
  }
  function circle(g, x, y, r, color, fill) {
    if (fill) { g.fillStyle = fill; g.beginPath(); g.arc(x, y, r, 0, 7); g.fill(); }
    seed = 1 + Math.abs(Math.round(x * 13 + y * 29 + r));
    g.strokeStyle = color || "#23201b"; g.lineWidth = 1.4; g.beginPath();
    for (let i = 0; i <= 26; i++) { const a = i / 24 * Math.PI * 2, k = r + wobble(Math.min(3, r * .16)); g[i ? "lineTo" : "moveTo"](x + Math.cos(a) * k, y + Math.sin(a) * k); }
    g.stroke();
  }
  function text(g, words, x, y, color = "#23201b", size = 16, align = "left") {
    // On a narrow screen the drawing shrinks; the letters shrink less, or they could not be read.
    const grow = g.canvas.clientWidth ? Math.min(1.6, Math.max(1, g.canvas.width / g.canvas.clientWidth * .75)) : 1;
    g.fillStyle = color; g.textAlign = align; g.font = Math.round(size * grow) + "px 'Shantell Sans', cursive"; g.fillText(words, x, y);
  }

  // A taped card with a title, a sentence, a canvas and room for controls.
  function lab(host, title, say, width, height) {
    host.classList.add("lab");
    host.innerHTML = `<h3 class="hand">${title}</h3><p>${say}</p><canvas width="${width}" height="${height}"></canvas><div class="controls"></div>`;
    const canvas = host.querySelector("canvas"), controls = host.querySelector(".controls");
    return { host, canvas, controls };
  }
  function once(change) {
    let waiting = false;
    return () => { if (waiting) return; waiting = true; requestAnimationFrame(() => { waiting = false; change(); }); };
  }
  function range(controls, name, min, max, value, step, show, change) {
    const later = once(change);
    const label = document.createElement("label");
    label.innerHTML = `<span>${name}</span><output></output><input type="range" min="${min}" max="${max}" step="${step}" value="${value}">`;
    controls.appendChild(label);
    const input = label.querySelector("input"), out = label.querySelector("output");
    const update = () => { out.textContent = show(+input.value); };
    input.addEventListener("input", () => { update(); later(); });
    update();
    return { get value() { return +input.value; }, set value(v) { input.value = v; update(); } };
  }
  function check(controls, name, on, change) {
    const label = document.createElement("label");
    label.className = "check";
    label.innerHTML = `<input type="checkbox" ${on ? "checked" : ""}> <span>${name}</span>`;
    controls.appendChild(label);
    const input = label.querySelector("input");
    input.addEventListener("change", change);
    return { get on() { return input.checked; }, set on(v) { input.checked = v; } };
  }
  // A line of numbers under the drawing: real text, so it wraps instead of landing on top of the sketch.
  function readout(host) {
    const line = document.createElement("div");
    line.className = "readout";
    host.querySelector("canvas").after(line);
    return (...parts) => (line.innerHTML = parts.map(([words, tone]) => `<span class="${tone || ""}">${words}</span>`).join(""));
  }
  // Where the pointer is, in the canvas's own pixels; calls move while the button or finger is down.
  function drag(canvas, move) {
    let down = false;
    const at = e => { const r = canvas.getBoundingClientRect(); return [(e.clientX - r.left) * canvas.width / r.width, (e.clientY - r.top) * canvas.height / r.height]; };
    canvas.addEventListener("pointerdown", e => { down = true; canvas.setPointerCapture(e.pointerId); move(...at(e), true); });
    canvas.addEventListener("pointermove", e => down && move(...at(e), false));
    canvas.addEventListener("pointerup", () => (down = false));
    canvas.style.cursor = "crosshair";
  }
  function quests(host, list) {
    const ul = document.createElement("ul");
    ul.className = "quests";
    ul.innerHTML = list.map(q => `<li>${q.say}</li>`).join("");
    host.appendChild(ul);
    return () => list.forEach((q, i) => q.done() && ul.children[i].classList.add("done"));
  }

  const sketches = {};
  addEventListener("DOMContentLoaded", async () => {
    await (document.fonts ? document.fonts.ready : 0);
    const build = el => sketches[el.dataset.sketch] && sketches[el.dataset.sketch](el);
    const near = new IntersectionObserver(entries => entries.forEach(e => {
      if (!e.isIntersecting) return;
      near.unobserve(e.target); e.target.style.minHeight = ""; build(e.target);
    }), { rootMargin: "500px" });
    document.querySelectorAll("[data-sketch]").forEach(el => { el.style.minHeight = "420px"; near.observe(el); });
  });
  return { T, line, circle, text, lab, range, check, drag, quests, readout, sketches };
})();
