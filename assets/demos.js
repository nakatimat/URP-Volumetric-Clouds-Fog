// Small demonstrations of ideas from the book. Each block with data-demo builds itself.
(() => {
  const pt = document.documentElement.lang.startsWith("pt");
  const T = (p, e) => (pt ? p : e);

  function box(el, title, text) {
    el.innerHTML = `<h3>${title}</h3><p>${text}</p><canvas width="640" height="260"></canvas>`;
    return el.querySelector("canvas").getContext("2d");
  }
  function slider(el, name, min, max, value, step) {
    const label = document.createElement("label");
    label.innerHTML = `${name} <input type="range" min="${min}" max="${max}" step="${step}" value="${value}"><output></output>`;
    el.appendChild(label);
    return { input: label.querySelector("input"), out: label.querySelector("output") };
  }

  // Coverage: the same noise, with and without equalisation.
  function coverage(el) {
    const ctx = box(el, T("Cobertura do céu", "Sky coverage"),
      T("Arraste a cobertura. Depois desligue a equalização e veja o controle quase não fazer nada nas pontas.",
        "Drag the coverage. Then turn equalisation off and see the slider do almost nothing near its ends."));
    const w = 320, h = 130, raw = new Float32Array(w * h);
    const hash = (x, y) => { let n = Math.imul(x, 374761393) ^ Math.imul(y, 668265263); n = Math.imul(n ^ (n >>> 13), 1274126177); return ((n ^ (n >>> 16)) >>> 0) / 4294967296; };
    const smooth = t => t * t * (3 - 2 * t);
    const value = (x, y) => { const i = Math.floor(x), j = Math.floor(y), u = smooth(x - i), v = smooth(y - j);
      const a = hash(i, j) + (hash(i + 1, j) - hash(i, j)) * u, b = hash(i, j + 1) + (hash(i + 1, j + 1) - hash(i, j + 1)) * u; return a + (b - a) * v; };
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
      let sum = 0, amp = .5, f = 1 / 48;
      for (let o = 0; o < 5; o++) { sum += amp * value(x * f, y * f); amp *= .5; f *= 2; }
      raw[y * w + x] = sum / .96875;
    }
    const order = Array.from(raw.keys()).sort((a, b) => raw[a] - raw[b]), equal = new Float32Array(raw.length);
    order.forEach((index, rank) => (equal[index] = rank / raw.length));
    const amount = slider(el, T("Cobertura", "Coverage"), 0, 1, .5, .01);
    const toggle = document.createElement("label");
    toggle.innerHTML = `<input type="checkbox" checked> ${T("Equalizar o ruído", "Equalise the noise")}`;
    el.appendChild(toggle);
    const check = toggle.querySelector("input"), small = document.createElement("canvas");
    small.width = w; small.height = h;
    const sctx = small.getContext("2d"), image = sctx.createImageData(w, h);
    function draw() {
      const c = +amount.input.value, noise = check.checked ? equal : raw, threshold = 1 - c;
      let covered = 0;
      for (let i = 0; i < noise.length; i++) {
        const d = Math.min(1, Math.max(0, (noise[i] - threshold) * 4));
        if (d > 0) covered++;
        const sky = i / noise.length;
        image.data[i * 4] = 70 + 60 * sky + (245 - 70 - 60 * sky) * d;
        image.data[i * 4 + 1] = 130 + 60 * sky + (246 - 130 - 60 * sky) * d;
        image.data[i * 4 + 2] = 215 + 25 * sky + (250 - 215 - 25 * sky) * d;
        image.data[i * 4 + 3] = 255;
      }
      sctx.putImageData(image, 0, 0);
      ctx.drawImage(small, 0, 0, 640, 260);
      amount.out.textContent = T("céu coberto: ", "covered: ") + Math.round(100 * covered / noise.length) + "%";
    }
    amount.input.oninput = check.onchange = draw;
    draw();
  }

  // Beer-Lambert: how much of what is behind still shows.
  function beer(el) {
    const ctx = box(el, "Beer-Lambert",
      T("Quanto do que está atrás ainda aparece depois de atravessar a névoa.", "How much of what is behind still shows after crossing the fog."));
    const density = slider(el, T("Densidade", "Density"), 0, .1, .02, .001);
    function draw() {
      const s = +density.input.value;
      ctx.clearRect(0, 0, 640, 260);
      for (let i = 0; i < 8; i++) {
        const d = i * 14, t = Math.exp(-s * d), x = 20 + i * 76;
        const mix = (a, b) => Math.round(a * t + b * (1 - t));
        ctx.fillStyle = "#070b16"; ctx.fillRect(x, 20, 64, 190);
        ctx.fillStyle = `rgb(${mix(230, 150)},${mix(120, 165)},${mix(50, 190)})`; ctx.fillRect(x + 8, 50, 48, 130);
        ctx.fillStyle = "#93a0c4"; ctx.font = "15px system-ui"; ctx.textAlign = "center";
        ctx.fillText(d + " m", x + 32, 232); ctx.fillText(Math.round(t * 100) + "%", x + 32, 252);
      }
      density.out.textContent = "σ = " + s.toFixed(3);
    }
    density.input.oninput = draw;
    draw();
  }

  // The depth slices of the fog grid.
  function slices(el) {
    const ctx = box(el, T("As 64 fatias da névoa", "The 64 fog slices"),
      T("Finas perto da câmera, grossas longe. Mude o expoente: 1 divide por igual, 2 é o usado no projeto.",
        "Thin near the camera, thick far away. Change the exponent: 1 splits evenly, 2 is what the project uses."));
    const power = slider(el, T("Expoente", "Exponent"), 1, 3, 2, .05);
    function draw() {
      const p = +power.input.value;
      ctx.clearRect(0, 0, 640, 260);
      for (let i = 0; i < 64; i++) {
        const a = Math.pow(i / 64, p), b = Math.pow((i + 1) / 64, p);
        const x0 = 30 + a * 590, x1 = 30 + b * 590, y0 = 130 - 20 - a * 90, y1 = 130 - 20 - b * 90;
        ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x1, y1); ctx.lineTo(x1, 260 - y1 - 40); ctx.lineTo(x0, 260 - y0 - 40); ctx.closePath();
        ctx.fillStyle = i % 2 ? "#3a5fa8" : "#6f9be0"; ctx.fill();
      }
      ctx.fillStyle = "#ffb866"; ctx.beginPath(); ctx.arc(18, 110, 9, 0, 7); ctx.fill();
      ctx.fillStyle = "#93a0c4"; ctx.font = "15px system-ui"; ctx.textAlign = "left";
      ctx.fillText(T("câmera", "camera"), 4, 248);
      power.out.textContent = p.toFixed(2) + " · " + T("1ª fatia: ", "1st slice: ") + (100 * Math.pow(1 / 64, p)).toFixed(2) + " m / 100 m";
    }
    power.input.oninput = draw;
    draw();
  }

  const demos = { coverage, beer, slices };
  document.querySelectorAll("[data-demo]").forEach(el => demos[el.dataset.demo](el));
})();
