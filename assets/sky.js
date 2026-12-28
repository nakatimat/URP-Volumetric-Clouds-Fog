// The sky in the browser: the same ideas of VolumetricClouds.shader, cut down to run in WebGL.
Sketch.sketches.sky = host => {
  const { T } = Sketch;
  const { canvas, controls } = Sketch.lab(host,
    T("Seu céu, ao vivo", "Your sky, live"),
    T("Este céu é calculado pixel a pixel no seu navegador, com as mesmas contas do shader. Arraste no céu para mudar o sol de lugar.",
      "This sky is computed pixel by pixel in your browser, with the same maths as the shader. Drag on the sky to move the sun."), 900, 500);
  const gl = canvas.getContext("webgl", { preserveDrawingBuffer: true });
  if (!gl) { host.querySelector("p").textContent = T("Seu navegador não tem WebGL.", "Your browser has no WebGL."); return; }

  const vertex = "attribute vec2 p; void main(){ gl_Position = vec4(p, 0.0, 1.0); }";
  const fragment = `precision highp float;
  uniform vec2 size; uniform float time, coverage, density, sunX, sunY, steps, wind, jitter, powder, multi;
  uniform sampler2D table;
  // 3D noise from a 2D table of random numbers (Inigo Quilez's trick): one read instead of eight hashes.
  float noise(vec3 x){ vec3 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
    vec2 uv = i.xy + vec2(37.0, 17.0) * i.z + f.xy;
    vec2 two = texture2D(table, (uv + 0.5) / 256.0).yx;
    return mix(two.x, two.y, f.z); }
  float cloud(vec3 p){
    float h = (p.y - 1.0) / 0.9; if (h < 0.0 || h > 1.0) return 0.0;
    vec3 q = p * 1.7 + vec3(time * wind * 0.05, 0.0, 0.0);
    float shape = 0.52 * noise(q) + 0.28 * noise(q * 2.1) + 0.2 * noise(q * 4.3);
    float profile = smoothstep(0.0, 0.1, h) * smoothstep(1.0, 0.35, h);
    float threshold = 0.78 - coverage * 0.56;
    float d = clamp((shape * (0.55 + 0.45 * profile) - threshold) * 6.0, 0.0, 1.0) * step(0.001, profile);
    d -= (noise(q * 6.0) * 0.6 + noise(q * 13.0) * 0.4) * 0.55 * (1.0 - d);
    return max(d, 0.0) * density;
  }
  float hg(float c, float g){ return (1.0 - g*g) / pow(abs(1.0 + g*g - 2.0*g*c), 1.5); }
  void main(){
    vec2 uv = (gl_FragCoord.xy - vec2(size.x * 0.5, 0.0)) / size.y;
    vec3 ray = normalize(vec3(uv.x, uv.y * 0.85 + 0.04, 1.0));
    vec3 sun = normalize(vec3(sunX, max(sunY, -0.05), 1.0));
    float low = clamp(1.0 - sun.y * 2.6, 0.0, 1.0);
    vec3 sunColor = mix(vec3(1.0, 0.96, 0.9), vec3(1.0, 0.5, 0.22), low);
    vec3 sky = mix(mix(vec3(0.74, 0.85, 0.95), vec3(0.98, 0.66, 0.45), low), mix(vec3(0.22, 0.45, 0.78), vec3(0.2, 0.25, 0.5), low), pow(clamp(ray.y, 0.0, 1.0), 0.55));
    float cosine = dot(ray, sun);
    sky += sunColor * (pow(max(cosine, 0.0), 900.0) * 1.6 + pow(max(cosine, 0.0), 12.0) * 0.14);
    if (ray.y < 0.012) { gl_FragColor = vec4(mix(vec3(0.2, 0.25, 0.2), sky, smoothstep(-0.004, 0.012, ray.y)), 1.0); return; }
    float t0 = 1.0 / max(ray.y, 0.02), t1 = 1.9 / max(ray.y, 0.02); t1 = min(t1, t0 + 8.0);
    float stepLength = (t1 - t0) / steps;
    float offset = mix(0.5, fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))), jitter);
    float t = t0 + stepLength * offset, transmittance = 1.0; vec3 light = vec3(0.0);
    float phase = mix(hg(cosine, -0.3), hg(cosine, 0.6), 0.5);
    for (int i = 0; i < 64; i++) {
      if (float(i) >= steps || transmittance < 0.03) break;
      vec3 p = ray * t; float d = cloud(p);
      if (d > 0.002) {
        float tau = 0.0;
        for (int k = 1; k <= 3; k++) tau += cloud(p + sun * 0.18 * float(k)) * 0.18;
        tau *= 9.0;
        float energy = mix(exp(-tau), (exp(-tau) + 0.5 * exp(-tau * 0.5) + 0.25 * exp(-tau * 0.25)) / 1.75, multi);
        energy *= mix(1.0, (1.0 - exp(-tau * 2.0)) * 2.0, 0.35 * powder);
        float absorbed = 1.0 - exp(-d * stepLength * 9.0);
        float h = (p.y - 1.0) / 0.9;
        vec3 ambient = mix(vec3(0.42, 0.45, 0.52), vec3(0.62, 0.72, 0.9), h) * (0.4 + 0.6 * h);
        light += transmittance * absorbed * (sunColor * energy * min(phase, 2.2) * 0.85 + ambient * 0.98 * mix(vec3(1.0), vec3(1.0, 0.78, 0.7), low));
        transmittance *= 1.0 - absorbed;
      }
      t += stepLength;
    }
    float fade = smoothstep(0.0, 0.14, ray.y);
    // The same idea as SoftLimit.hlsl: only the bright part of the cloud is squeezed, so it never burns to white.
    float opacity = max(1.0 - transmittance, 0.0001); vec3 body = light / opacity;
    float peak = max(body.r, max(body.g, body.b));
    if (peak > 0.6) body *= (0.6 + 0.36 * (1.0 - exp(-(peak - 0.6) / 0.36))) / peak;
    vec3 color = mix(sky, sky * transmittance + body * opacity, fade);
    gl_FragColor = vec4(color, 1.0);
  }`;
  const shader = (type, source) => { const s = gl.createShader(type); gl.shaderSource(s, source); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) console.error(gl.getShaderInfoLog(s)); return s; };
  const program = gl.createProgram();
  gl.attachShader(program, shader(gl.VERTEX_SHADER, vertex)); gl.attachShader(program, shader(gl.FRAGMENT_SHADER, fragment));
  gl.linkProgram(program); gl.useProgram(program);
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
  const p = gl.getAttribLocation(program, "p"); gl.enableVertexAttribArray(p); gl.vertexAttribPointer(p, 2, gl.FLOAT, false, 0, 0);
  const places = {};
  const u = name => places[name] || (places[name] = gl.getUniformLocation(program, name));
  // The table of random numbers; the green channel is the red one shifted, which is what joins two slices of noise.
  const table = new Uint8Array(256 * 256 * 4);
  for (let i = 0; i < 256 * 256; i++) table[i * 4] = Math.random() * 256;
  for (let y = 0; y < 256; y++) for (let x = 0; x < 256; x++) table[(y * 256 + x) * 4 + 1] = table[(((y - 17) & 255) * 256 + ((x - 37) & 255)) * 4];
  gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 256, 256, 0, gl.RGBA, gl.UNSIGNED_BYTE, table);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);

  let touched = performance.now(), asked = false, widest = 720, sunX = 0.35, sunY = 0.5, visible = true, start = performance.now(), sawStripes = false;
  const changed = () => { touched = performance.now(); ask(); };
  const percent = v => Math.round(v * 100) + "%";
  const coverage = Sketch.range(controls, T("Cobertura", "Coverage"), 0, 1, .48, .01, percent, changed);
  const density = Sketch.range(controls, T("Densidade", "Density"), .2, 2, 1, .05, v => v.toFixed(2), changed);
  const steps = Sketch.range(controls, T("Passos do raio", "Ray steps"), 6, 64, 40, 1, v => v, changed);
  const wind = Sketch.range(controls, T("Vento", "Wind"), 0, 4, 1, .1, v => v.toFixed(1), changed);
  const jitter = Sketch.check(controls, T("Jitter (começar cada raio num ponto diferente)", "Jitter (start each ray at a different point)"), true, changed);
  const multi = Sketch.check(controls, T("Espalhamento múltiplo", "Multiple scattering"), true, changed);
  const powder = Sketch.check(controls, T("Efeito powder", "Powder effect"), true, changed);

  const presets = document.createElement("div");
  presets.className = "presets";
  [[T("Meio-dia", "Noon"), .42, 1, .3, .8], [T("Fim de tarde", "Sunset"), .5, 1, -.45, .09], [T("Tempo fechando", "Closing in"), .82, 1.6, .2, .45], [T("Contra a luz", "Backlit"), .55, .8, 0, .28]]
    .forEach(([name, c, d, x, y]) => {
      const b = document.createElement("button"); b.textContent = name;
      b.onclick = () => { coverage.value = c; density.value = d; sunX = x; sunY = y; changed(); };
      presets.appendChild(b);
    });
  host.appendChild(presets);
  const mark = Sketch.quests(host, [
    { say: T("Faça um pôr do sol: leve o sol bem para perto do horizonte.", "Make a sunset: take the sun close to the horizon."), done: () => sunY < .14 },
    { say: T("Feche o céu (cobertura acima de 90%).", "Close the sky (coverage above 90%)."), done: () => coverage.value > .9 },
    { say: T("Ache as listras: desligue o jitter e use menos de 14 passos.", "Find the banding: turn jitter off and use fewer than 14 steps."), done: () => !jitter.on && steps.value < 14 && (sawStripes = true) },
    { say: T("Agora esconda as listras sem aumentar os passos.", "Now hide the banding without adding steps."), done: () => sawStripes && jitter.on && steps.value < 14 },
  ]);

  Sketch.drag(canvas, (x, y) => { sunX = (x - canvas.width / 2) / canvas.height; sunY = Math.max(.02, (canvas.height - y) / canvas.height); changed(); });
  // The picture is drawn smaller than it is shown (clouds are soft) and smaller still on a slow machine.
  function fit() {
    if (!canvas.clientWidth) return;
    const width = Math.round(Math.min(widest, canvas.clientWidth)), height = Math.round(width * canvas.clientHeight / canvas.clientWidth);
    if (Math.abs(canvas.width - width) > 2 || Math.abs(canvas.height - height) > 2) { canvas.width = width; canvas.height = height; }
  }
  // Any number of slider events between two screen refreshes make one drawing.
  function ask() {
    if (asked) return;
    asked = true;
    requestAnimationFrame(() => { asked = false; tick(); });
  }
  addEventListener("resize", ask);
  function tick() {
    fit();
    gl.viewport(0, 0, canvas.width, canvas.height);
    gl.uniform2f(u("size"), canvas.width, canvas.height);
    gl.uniform1f(u("time"), (performance.now() - start) / 1000);
    [["coverage", coverage.value], ["density", density.value], ["sunX", sunX], ["sunY", sunY], ["steps", steps.value],
     ["wind", wind.value], ["jitter", +jitter.on], ["multi", +multi.on], ["powder", +powder.on]].forEach(([n, v]) => gl.uniform1f(u(n), v));
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    mark();
  }
  new IntersectionObserver(entries => (visible = entries[0].isIntersecting)).observe(canvas);
  canvas.addEventListener("pointermove", () => (touched = performance.now()));
  canvas.draw = tick;   // for measuring how long a frame takes
  // The wind only blows while someone is there: it rests after 20 seconds, out of sight or in a hidden tab.
  const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
  let last = 0;
  setInterval(() => {
    const now = performance.now();
    if (!visible || still || document.hidden || wind.value <= 0 || now - touched > 20000 || now - last < 80) return;
    last = now;
    ask();
  }, 100);
  // One honest timing (waiting for the graphics card to finish) picks the size for this machine.
  const pixel = new Uint8Array(4), finish = () => gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
  tick(); finish();   // the first drawing also prepares the shader: not counted
  const before = performance.now();
  tick(); finish(); tick(); finish();
  const cost = (performance.now() - before) / 2;
  if (cost > 12) { widest = Math.max(320, Math.round(720 * Math.sqrt(12 / cost))); tick(); }
  tick();
};
