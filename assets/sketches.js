// The pencil sketches that can be played with.
(() => {
  const { T, line, circle, text, lab, range, check, drag, quests, readout, sketches } = Sketch;
  const INK = "#23201b", RED = "#b23a24", BLUE = "#1d4f80", SOFT = "#6a6255", PAPER = "#fbf8f0";
  const clear = g => { g.fillStyle = PAPER; g.fillRect(0, 0, g.canvas.width, g.canvas.height); };
  const hash = (x, y) => { let n = Math.imul(x | 0, 374761393) ^ Math.imul(y | 0, 668265263); n = Math.imul(n ^ (n >>> 13), 1274126177); return ((n ^ (n >>> 16)) >>> 0) / 4294967296; };
  const noise = (x, y) => { const i = Math.floor(x), j = Math.floor(y), s = t => t * t * (3 - 2 * t), u = s(x - i), v = s(y - j);
    const a = hash(i, j) + (hash(i + 1, j) - hash(i, j)) * u, b = hash(i, j + 1) + (hash(i + 1, j + 1) - hash(i, j + 1)) * u; return a + (b - a) * v; };

  // One ray through a cloud, step by step.
  sketches.march = host => {
    const { canvas, controls } = lab(host, T("Um raio atravessando a nuvem", "One ray through a cloud"),
      T("Arraste o olho (embaixo) e o sol. Cada bolinha é um passo; o risco azul é o caminho que o passo faz até o sol.",
        "Drag the eye (bottom) and the sun. Each dot is one step; the blue stroke is that step's path toward the sun."), 640, 360);
    const g = canvas.getContext("2d");
    const blobs = [[300, 140, 70], [360, 125, 62], [252, 160, 48], [415, 160, 46], [335, 165, 60]];
    let eye = [110, 325], sun = [560, 50], grabbed = eye;
    const say = readout(host);
    const density = (x, y) => Math.min(1, blobs.reduce((d, [bx, by, r]) => d + Math.max(0, 1 - Math.hypot(x - bx, y - by) / r), 0));
    const steps = range(controls, T("Passos", "Steps"), 4, 40, 14, 1, v => v, draw);
    const thick = range(controls, T("Densidade da nuvem", "Cloud density"), .2, 3, 1, .1, v => v.toFixed(1), draw);
    function draw() {
      clear(g);
      for (let y = 40; y < 260; y += 5) for (let x = 150; x < 520; x += 5) {
        const d = density(x, y);
        if (d > 0) { g.fillStyle = `rgba(29,79,128,${d * .42 * Math.sqrt(thick.value)})`; g.fillRect(x, y, 5, 5); }
      }
      blobs.forEach(([x, y, r]) => circle(g, x, y, r * .72, "#1d4f8055"));
      const end = [eye[0] + (335 - eye[0]) * 1.9, eye[1] + (145 - eye[1]) * 1.9], n = steps.value;
      const length = Math.hypot(end[0] - eye[0], end[1] - eye[1]) / n;
      let through = 1, gathered = 0;
      line(g, eye[0], eye[1], end[0], end[1], INK);
      for (let i = 0; i < n; i++) {
        const t = (i + .5) / n, x = eye[0] + (end[0] - eye[0]) * t, y = eye[1] + (end[1] - eye[1]) * t, d = density(x, y) * thick.value;
        let light = 1;
        if (d > 0) {
          let tau = 0;
          const dx = sun[0] - x, dy = sun[1] - y, far = Math.hypot(dx, dy);
          for (let k = 1; k <= 8; k++) tau += density(x + dx / far * k * 14, y + dy / far * k * 14) * thick.value * 14;
          light = (Math.exp(-tau * .02) + .5 * Math.exp(-tau * .01) + .25 * Math.exp(-tau * .005)) / 1.75;
          line(g, x, y, x + dx / far * 34, y + dy / far * 34, `rgba(29,79,128,${.25 + light * .7})`, 1.2);
          const absorbed = 1 - Math.exp(-d * length * .025);
          gathered += through * absorbed * light; through *= 1 - absorbed;
        }
        const shade = d > 0 ? Math.round(70 + 185 * light) : 251;
        circle(g, x, y, 5.5, d > 0 ? INK : SOFT, `rgb(${shade},${shade},${d > 0 ? shade - 12 : 240})`);
      }
      circle(g, sun[0], sun[1], 17, RED, "#f0c94a"); text(g, T("sol", "sun"), sun[0], sun[1] + 36, RED, 15, "center");
      circle(g, eye[0], eye[1], 11, INK, PAPER); circle(g, eye[0], eye[1], 4, INK, INK); text(g, T("olho", "eye"), eye[0] - 18, eye[1] + 5, INK, 15, "right");
      say([T("passa de trás: ", "from behind: ") + Math.round(through * 100) + "%"],
        [T("luz que vem da nuvem: ", "light from the cloud: ") + Math.round(gathered * 100) + "%", "blue"]);
    }
    drag(canvas, (x, y, first) => {
      if (first) grabbed = Math.hypot(x - sun[0], y - sun[1]) < Math.hypot(x - eye[0], y - eye[1]) ? sun : eye;
      grabbed[0] = Math.max(15, Math.min(625, x)); grabbed[1] = Math.max(15, Math.min(345, y)); draw();
    });
    draw();
  };

  // Cellular noise: move the points and watch the puffs.
  sketches.worley = host => {
    const { canvas, controls } = lab(host, T("Os pontinhos que viram couve-flor", "The dots that become cauliflower"),
      T("Cada pixel pergunta: qual o ponto mais perto de mim? Arraste os pontos, ou clique num lugar vazio para criar outro.",
        "Each pixel asks: which point is closest to me? Drag the points, or click an empty spot to add one."), 640, 300);
    const g = canvas.getContext("2d"), small = document.createElement("canvas");
    small.width = 160; small.height = 75;
    const sg = small.getContext("2d"), image = sg.createImageData(160, 75);
    let points = Array.from({ length: 12 }, (_, i) => [50 + (i % 4) * 180 + hash(i, 1) * 70 - 35, 55 + Math.floor(i / 4) * 95 + hash(i, 2) * 50 - 25]), held = -1;
    const invert = check(controls, T("Inverter (é assim que vira nuvem)", "Invert (this is what makes cloud)"), false, draw);
    const dots = check(controls, T("Mostrar os pontos", "Show the points"), true, draw);
    function draw() {
      for (let y = 0; y < 75; y++) for (let x = 0; x < 160; x++) {
        let near = 1e9;
        for (const [px, py] of points) near = Math.min(near, (px - x * 4) ** 2 + (py - y * 4) ** 2);
        let v = Math.min(1, Math.sqrt(near) / 110);
        if (invert.on) v = 1 - v;
        const i = (y * 160 + x) * 4;
        image.data[i] = 29 + 222 * v; image.data[i + 1] = 62 + 186 * v; image.data[i + 2] = 100 + 140 * v; image.data[i + 3] = 255;
      }
      sg.putImageData(image, 0, 0); g.drawImage(small, 0, 0, 640, 300);
      if (dots.on) points.forEach(([x, y]) => circle(g, x, y, 7, INK, "#f0c94a"));
    }
    drag(canvas, (x, y, first) => {
      if (first) {
        held = points.findIndex(([px, py]) => Math.hypot(px - x, py - y) < 18);
        if (held < 0) held = points.push([x, y]) - 1;
      }
      points[held] = [x, y]; draw();
    });
    draw();
  };

  sketches.coverage = host => {
    const { canvas, controls } = lab(host, T("Por que equalizar o ruído", "Why equalise the noise"),
      T("Puxe a cobertura de ponta a ponta. Depois desligue a equalização e repita: o controle fica “morto” nas pontas.",
        "Drag coverage from end to end. Then turn equalising off and repeat: the slider goes “dead” at both ends."), 640, 300);
    const g = canvas.getContext("2d"), w = 160, h = 58, raw = new Float32Array(w * h);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
      let sum = 0, amp = .5, f = 1 / 24;
      for (let o = 0; o < 4; o++) { sum += amp * noise(x * f, y * f); amp *= .5; f *= 2; }
      raw[y * w + x] = sum / .9375;
    }
    const equal = new Float32Array(raw.length);
    Array.from(raw.keys()).sort((a, b) => raw[a] - raw[b]).forEach((index, rank) => (equal[index] = rank / raw.length));
    const small = document.createElement("canvas"); small.width = w; small.height = h;
    const sg = small.getContext("2d"), image = sg.createImageData(w, h);
    const say = readout(host);
    const amount = range(controls, T("Cobertura", "Coverage"), 0, 1, .5, .01, v => Math.round(v * 100) + "%", draw);
    const equalise = check(controls, T("Equalizar", "Equalise"), true, draw);
    function draw() {
      const values = equalise.on ? equal : raw, threshold = 1 - amount.value, bars = new Array(32).fill(0);
      let covered = 0;
      for (let i = 0; i < values.length; i++) {
        const d = Math.min(1, Math.max(0, (values[i] - threshold) * 5));
        if (d > 0) covered++;
        bars[Math.min(31, Math.floor(values[i] * 32))]++;
        image.data.set([122 + 130 * d, 165 + 83 * d, 204 + 36 * d, 255], i * 4);
      }
      sg.putImageData(image, 0, 0); clear(g); g.drawImage(small, 0, 0, 640, 210);
      const top = Math.max(...bars);
      bars.forEach((n, i) => { g.fillStyle = (i + .5) / 32 > threshold ? RED : "#cfc4ac"; const bh = n / top * 62; g.fillRect(12 + i * 19.3, 288 - bh, 15, bh); });
      line(g, 8, 289, 632, 289);
      say([T("céu coberto: ", "sky covered: ") + Math.round(100 * covered / values.length) + "%", "red"],
        [T("barras: quantos pixels têm cada valor", "bars: how many pixels hold each value"), "soft"]);
    }
    draw();
  };

  sketches.beer = host => {
    const { canvas, controls } = lab(host, T("Quanto ainda se vê através da névoa", "How much you still see through fog"),
      T("A mesma casinha, cada vez mais longe. Engrosse a névoa.", "The same little house, farther each time. Thicken the fog."), 640, 268);
    const g = canvas.getContext("2d");
    const density = range(controls, T("Densidade σ", "Density σ"), 0, .1, .02, .001, v => v.toFixed(3), draw);
    function draw() {
      clear(g);
      for (let i = 0; i < 6; i++) {
        const metres = i * 20, t = Math.exp(-density.value * metres), x = 30 + i * 102, mix = c => Math.round(c[0] * t + c[1] * (1 - t));
        const color = (a, b, c) => `rgb(${mix([a, 190])},${mix([b, 197])},${mix([c, 205])})`;
        g.fillStyle = color(196, 224, 236); g.fillRect(x - 12, 20, 92, 160);
        g.fillStyle = color(178, 58, 36); g.fillRect(x + 6, 100, 54, 62);
        g.fillStyle = color(35, 32, 27); g.beginPath(); g.moveTo(x, 100); g.lineTo(x + 33, 66); g.lineTo(x + 66, 100); g.fill(); g.fillRect(x + 26, 128, 16, 34);
        line(g, x - 12, 20, x + 80, 20); line(g, x + 80, 20, x + 80, 180); line(g, x + 80, 180, x - 12, 180); line(g, x - 12, 180, x - 12, 20);
        text(g, metres + " m", x + 34, 212, INK, 16, "center"); text(g, Math.round(t * 100) + "%", x + 34, 250, BLUE, 16, "center");
      }
    }
    draw();
  };

  sketches.slices = host => {
    const { canvas, controls } = lab(host, T("Onde a névoa gasta seu esforço", "Where the fog spends its effort"),
      T("São 64 fatias entre a câmera e o fim da névoa. Com expoente 1 são iguais; com 2, o do projeto, sobra detalhe perto de você.",
        "There are 64 slices between the camera and the end of the fog. With exponent 1 they are even; with 2, the project's, detail gathers near you."), 640, 240);
    const g = canvas.getContext("2d");
    const say = readout(host);
    const power = range(controls, T("Expoente", "Exponent"), 1, 3, 2, .05, v => v.toFixed(2), draw);
    function draw() {
      clear(g);
      const x = s => 44 + Math.pow(s, power.value) * 576, half = s => 12 + Math.pow(s, power.value) * 80;
      for (let i = 0; i <= 64; i++) { const s = i / 64; line(g, x(s), 108 - half(s), x(s), 108 + half(s), i % 8 ? "#1d4f8088" : RED, i % 8 ? 1 : 1.6); }
      line(g, x(0), 96, x(1), 16); line(g, x(0), 120, x(1), 200);
      circle(g, 26, 108, 11, INK, "#f0c94a"); text(g, T("câmera", "camera"), 8, 148, INK, 15);
      const near = Math.round(64 * Math.pow(.2, 1 / power.value));
      say([T("fatias nos primeiros 20% do caminho: ", "slices in the first 20% of the way: ") + near + " / 64", "blue"]);
    }
    draw();
  };

  // Why the island went dark: a slanted sun through a layer of small clouds.
  sketches.island = host => {
    const { canvas, controls } = lab(host, T("Por que a ilha ficou no escuro", "Why the island went dark"),
      T("Vista de lado. Cada risco é um raio de sol; os vermelhos foram barrados por nuvem. Baixe o sol e veja o que acontece com o chão.",
        "Side view. Each stroke is a sun ray; red ones were stopped by a cloud. Lower the sun and watch the ground."), 640, 334);
    const g = canvas.getContext("2d");
    let wind = 0;
    const say = readout(host);
    const sun = range(controls, T("Altura do sol", "Sun height"), 8, 80, 46, 1, v => v + "°", touch);
    const size = range(controls, T("Tamanho das nuvens", "Cloud size"), 30, 220, 60, 5, v => Math.round(v * 13) + " m", touch);
    const thick = range(controls, T("Espessura da camada", "Layer thickness"), 15, 140, 55, 5, v => Math.round(v * 8) + " m", touch);
    range(controls, T("Empurre o vento", "Push the wind"), 0, 900, 0, 5, v => "→", () => draw()).value = 0;
    const windInput = controls.lastChild.querySelector("input");
    const mark = quests(host, [
      { say: T("Deixe mais de 80% do chão na sombra.", "Get over 80% of the ground in shade."), done: () => touched && share > .8 },
      { say: T("Sem subir o sol, traga a sombra para menos de 40%.", "Without raising the sun, bring shade under 40%."), done: () => touched && sun.value <= 22 && share < .4 },
    ]);
    let share = 0, touched = false;
    function touch() { touched = true; draw(); }
    const inside = (x, y, base) => y < base && y > base - thick.value && noise((x - wind) / size.value, y / (size.value * .5)) > .66;
    function draw() {
      wind = +windInput.value;
      clear(g);
      const base = 175, ground = 285, a = sun.value * Math.PI / 180, dx = Math.cos(a), dy = -Math.sin(a);
      line(g, 0, base, 640, base, "#cfc4ac"); line(g, 0, base - thick.value, 640, base - thick.value, "#cfc4ac");
      for (let y = base - thick.value; y < base; y += 2) for (let x = 0; x < 640; x += 2)
        if (inside(x, y, base)) { g.fillStyle = "#1d4f8066"; g.fillRect(x, y, 2, 2); }
      let shaded = 0, total = 0;
      for (let gx = 20; gx <= 440; gx += 6) {
        let blocked = false;
        const reach = (ground - base + thick.value) / -dy;
        for (let t = (ground - base) / -dy; t <= reach && !blocked; t += 3) blocked = inside(gx + dx * t, ground + dy * t, base);
        total++; if (blocked) shaded++;
        g.fillStyle = blocked ? "#3d3830" : "#e2b93c"; g.fillRect(gx, ground, 6, 12);
        if (gx % 30 === 20) line(g, gx, ground, gx + dx * reach, ground + dy * reach, blocked ? "#b23a2499" : "#c9930f77", 1);
      }
      share = shaded / total;
      line(g, 0, ground, 640, ground); line(g, 20, ground + 13, 446, ground + 13);
      text(g, T("a ilha", "the island"), 230, 326, INK, 15, "center");
      say([T("na sombra: ", "in shade: ") + Math.round(share * 100) + "%", "red big"]);
      mark();
    }
    draw();
  };

  // The bug of the transparent things, to drag around.
  sketches.glass = host => {
    const { canvas, controls } = lab(host, T("O vidro que pegava a névoa da montanha", "The glass that wore the mountain's fog"),
      T("Arraste o vidro para perto e para longe. No jeito antigo ele sempre recebe a névoa do que está atrás.",
        "Drag the pane near and far. The old way it always gets the fog of what is behind it."), 640, 292);
    const g = canvas.getContext("2d");
    let pane = 190;
    const say = readout(host);
    const fixed = check(controls, T("Com a correção", "With the fix"), false, draw);
    const density = range(controls, T("Névoa", "Fog"), .002, .03, .012, .001, v => v.toFixed(3), draw);
    const fogged = (rgb, metres) => { const t = Math.exp(-density.value * metres); return `rgb(${rgb.map((c, i) => Math.round(c * t + [190, 197, 205][i] * (1 - t))).join(",")})`; };
    function draw() {
      clear(g);
      const metres = (pane - 70) * .45, mountain = 240;
      circle(g, 56, 170, 11, INK, PAPER); circle(g, 56, 170, 4, INK, INK);
      g.fillStyle = "#6f8a62"; g.beginPath(); g.moveTo(490, 215); g.lineTo(560, 75); g.lineTo(625, 215); g.fill();
      line(g, 490, 215, 560, 75); line(g, 560, 75, 625, 215); line(g, 20, 215, 625, 215);
      g.setLineDash([6, 6]); line(g, 70, 170, 540, 140, "#6a6255aa", 1); g.setLineDash([]);
      g.fillStyle = "#4aa6b533"; g.fillRect(pane - 8, 90, 16, 125);
      line(g, pane - 8, 90, pane + 8, 90, BLUE); line(g, pane + 8, 90, pane + 8, 215, BLUE); line(g, pane - 8, 215, pane - 8, 90, BLUE);
      text(g, T("vidro a ", "glass at ") + Math.round(metres) + " m", pane, 78, BLUE, 15, "center");
      text(g, T("montanha a 240 m", "mountain at 240 m"), 620, 236, INK, 15, "right");
      const used = fixed.on ? metres : mountain;
      g.fillStyle = fogged([40, 130, 150], used); g.fillRect(pane - 45, 250, 90, 34);
      say([T("o quadrado é a cor com que o vidro aparece", "the block is the colour the glass shows"), "soft"],
        [T("névoa usada: a de ", "fog used: that of ") + Math.round(used) + " m", fixed.on ? "blue" : "red"]);
    }
    drag(canvas, x => { pane = Math.max(100, Math.min(450, x)); draw(); });
    draw();
  };

  // Ground fog seen from above: a body dragged through it, erasing or pushing.
  sketches.stir = host => {
    const { canvas, controls } = lab(host, T("Apagar ou empurrar?", "Erase or push?"),
      T("Névoa vista de cima. Arraste o corpo através dela. Sem a marca, ela só some; com a marca, o desenho é carregado junto.",
        "Fog seen from above. Drag the body through it. Unticked, it only vanishes; ticked, the drawing is carried along."), 640, 360);
    const g = canvas.getContext("2d");
    const size = 8, wide = 80, tall = 45, radius = 42;
    const left = new Float32Array(wide * tall).fill(1), dx = new Float32Array(wide * tall), dy = new Float32Array(wide * tall);
    let bx = 320, by = 180, running = false;
    const push = check(controls, T("Empurrar o desenho", "Push the drawing"), true, wake);
    const refill = range(controls, T("Volta da névoa", "Refill"), 0, 1, .3, .05, v => v.toFixed(2), wake);
    function draw() {
      clear(g);
      for (let j = 0; j < tall; j++) for (let i = 0; i < wide; i++) {
        const k = j * wide + i, x = i * size - dx[k], y = j * size - dy[k];
        const bank = noise(x / 74, y / 74) * .65 + noise(x / 27 + 9, y / 27) * .35;
        const amount = Math.max(0, Math.min(1, (bank - .34) / .28)) * Math.min(1.3, left[k]);
        g.fillStyle = `rgba(29,79,128,${(amount * .62).toFixed(3)})`;
        g.fillRect(i * size, j * size, size, size);
      }
      circle(g, bx, by, 14, INK, "#f0c94a");
    }
    // Runs only while something is still settling, so an idle page costs nothing.
    function step() {
      let busy = false;
      const back = .002 + refill.value * .03;
      for (let k = 0; k < left.length; k++) {
        left[k] += (1 - left[k]) * back; dx[k] *= .99; dy[k] *= .99;
        if (Math.abs(1 - left[k]) > .02 || Math.abs(dx[k]) + Math.abs(dy[k]) > 1) busy = true;
      }
      draw();
      if (busy) requestAnimationFrame(step); else running = false;
    }
    function wake() { if (!running) { running = true; requestAnimationFrame(step); } }
    function move(x, y, pressed) {
      const mx = pressed ? 0 : x - bx, my = pressed ? 0 : y - by;
      bx = x; by = y;
      for (let j = 0; j < tall; j++) for (let i = 0; i < wide; i++) {
        const k = j * wide + i, far = Math.hypot(i * size - x, j * size - y), near = Math.max(0, 1 - far / (radius * 1.8));
        if (!near) continue;
        if (push.on) {
          dx[k] += mx * near; dy[k] += my * near;
          const long = Math.hypot(dx[k], dy[k]);
          if (long > 48) { dx[k] *= 48 / long; dy[k] *= 48 / long; }
          if (far < radius) left[k] += (.6 - left[k]) * .25;
        } else if (far < radius) left[k] *= .6;
      }
      wake();
    }
    drag(canvas, move);
    draw();
  };
})();
