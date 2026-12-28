"""Builds the site from the wiki pages. Usage: python build.py <folder of the wiki repository>. Needs the GitHub CLI (gh)."""
import hashlib, html, json, re, subprocess, sys

WIKI = sys.argv[1]
REPO = "https://github.com/nakatimat/URP-Volumetric-Clouds-Fog"
SITE = "https://nakatimat.github.io/URP-Volumetric-Clouds-Fog/"
# Paste here the code Google Search Console gives for the "HTML tag" check, then build again.
GOOGLE_VERIFICATION = ""
# What people type into a search engine, one title and one description per page.
SEO = {
    "en": {
        "index": ("Unity URP Volumetric Fog, Clouds and Voxel Fog (free, open source)",
                  "Free volumetric fog, volumetric clouds, god rays and interactive ground fog for Unity 6 URP, with source code, demos and a technical document."),
        "01-overview": ("How volumetric clouds and fog work in Unity URP", "Raymarching explained for Unity 6 URP: how volumetric clouds and fog are drawn, step by step, with simulations."),
        "02-noise": ("Perlin-Worley noise for volumetric clouds in Unity", "How the 3D Worley and Perlin noise textures that shape volumetric clouds are generated and sampled."),
        "03-clouds": ("Volumetric clouds shader for Unity URP, explained", "HDRP style raymarched volumetric clouds written for URP: density, lighting, multiple scattering and temporal accumulation."),
        "04-fog": ("Volumetric fog and god rays in Unity URP (froxels)", "Froxel volumetric fog with light shafts, point lights and screen space god rays for URP Render Graph."),
        "05-shadows": ("Cloud shadows and fog on transparent objects in URP", "Cloud shadows through a light cookie, and correct volumetric fog on glass and particles in Unity URP."),
        "06-problems": ("Volumetric fog artifacts in Unity and how to fix them", "Light leaking through walls, banding, grain and missing shadows: causes and fixes found while building URP fog and clouds."),
        "07-voxel-fog": ("Interactive voxel fog for Unity URP: ground fog that reacts to the player", "How to make ground fog that the player pushes: a compute shader grid, stable fluids and a carried noise field."),
        "08-limits-references": ("Unity URP volumetric fog: technical limitations and research references", "Requirements and limits of the URP volumetric fog and clouds, and the papers and talks behind them."),
    },
    "pt": {
        "index": ("Névoa volumétrica, nuvens e fog voxel para Unity URP (grátis e open source)",
                  "Névoa volumétrica, nuvens volumétricas, god rays e névoa interativa no chão para Unity 6 URP, com código, demonstrações e documento técnico."),
        "01-visao-geral": ("Como funcionam nuvens e névoa volumétricas na Unity URP", "Raymarching explicado para Unity 6 URP: como nuvens e névoa volumétricas são desenhadas, passo a passo, com simulações."),
        "02-ruidos": ("Ruído Perlin-Worley para nuvens volumétricas na Unity", "Como são geradas e lidas as texturas 3D de ruído Worley e Perlin que dão forma às nuvens volumétricas."),
        "03-nuvens": ("Shader de nuvens volumétricas para Unity URP, explicado", "Nuvens volumétricas com raymarching no estilo do HDRP, escritas para URP: densidade, luz, espalhamento e acumulação."),
        "04-nevoa": ("Névoa volumétrica e god rays na Unity URP (froxels)", "Névoa volumétrica em froxels com feixes de luz, luzes pontuais e god rays para URP em Render Graph."),
        "05-sombras": ("Sombra de nuvens e névoa em objetos transparentes na URP", "Sombra de nuvens pelo cookie da luz, e névoa volumétrica correta em vidro e partículas na Unity URP."),
        "06-problemas": ("Artefatos de névoa volumétrica na Unity e como corrigir", "Luz vazando pela parede, faixas, grão e sombras sumidas: causas e correções na névoa e nas nuvens para URP."),
        "07-nevoa-voxel": ("Névoa voxel interativa na Unity URP: fog no chão que reage ao jogador", "Como fazer uma névoa no chão que o jogador empurra: grade em compute shader, stable fluids e ruído arrastado."),
        "08-limites-referencias": ("Névoa volumétrica na Unity URP: limitações técnicas e referências", "Requisitos e limites da névoa e das nuvens volumétricas para URP, e os artigos e palestras em que se apoiam."),
    },
}
CHAPTERS = {
    "en": [("1.-Overview", "01-overview", ["march"]), ("2.-Noise", "02-noise", ["worley", "coverage"]), ("3.-Clouds", "03-clouds", ["sky"]),
           ("4.-Fog-and-sun-rays", "04-fog", ["beer", "slices"]), ("5.-Shadows-and-transparents", "05-shadows", ["island", "glass"]),
           ("6.-Problems-and-fixes", "06-problems", []), ("7.-Voxel-fog", "07-voxel-fog", ["stir"]),
           ("8.-Limits-and-references", "08-limits-references", [])],
    "pt": [("1.-Visão-geral", "01-visao-geral", ["march"]), ("2.-Ruídos", "02-ruidos", ["worley", "coverage"]), ("3.-Nuvens", "03-nuvens", ["sky"]),
           ("4.-Névoa-e-raios-de-sol", "04-nevoa", ["beer", "slices"]), ("5.-Sombras-e-transparentes", "05-sombras", ["island", "glass"]),
           ("6.-Problemas-e-correções", "06-problemas", []), ("7.-Névoa-em-voxel", "07-nevoa-voxel", ["stir"]),
           ("8.-Limites-e-referências", "08-limites-referencias", [])],
}
TEXT = {
    "en": dict(lang="en", other="pt", shout="Bring Unity HDRP into <mark>your URP project!</mark>", kicker="technical document: volumetric clouds and fog", other_name="em português", code="code", try_="Try it",
        title="Clouds and fog in URP · technical document",
        sub="Technical document on volumetric clouds, volumetric fog, god rays and interactive voxel ground fog for Unity 6 URP, with simulations.",
        hello="The simulations run in the browser. The sky below gathers the whole technique in one picture; the chapters explain each part.",
        margin="drag on the sky!",
        chapters="Chapters", more="More simulations", photo="The real thing, in Unity", alt="Volumetric clouds and volumetric fog in a Unity URP scene with a colonnade",
        join="How to contribute",
        join_text="The code is open, under the MIT license. Forks, fixes, improvements and reports of confusing passages are welcome.",
        issue="open an issue", guide="how to contribute", note="Effects in the style of HDRP, written for URP. No HDRP code; not affiliated with Unity.",
        back="all pages", prev="before", next="next"),
    "pt": dict(lang="pt-BR", other="en", shout="Traga o HDRP da Unity <mark>para o seu projeto URP!</mark>", kicker="documento técnico: nuvens e névoa volumétricas", other_name="in English", code="código", try_="Experimente",
        title="Nuvens e névoa na URP · documento técnico",
        sub="Documento técnico sobre nuvens volumétricas, névoa volumétrica, god rays e névoa voxel interativa para Unity 6 URP, com simulações.",
        hello="As simulações rodam no navegador. O céu abaixo reúne a técnica inteira numa única imagem; os capítulos explicam cada parte.",
        margin="arraste no céu!",
        chapters="Capítulos", more="Mais simulações", photo="O de verdade, na Unity", alt="Nuvens e névoa volumétricas numa cena da Unity URP com colunas",
        join="Como contribuir",
        join_text="O código é aberto, sob licença MIT. São bem-vindos forks, correções, melhorias e avisos sobre trechos confusos deste documento.",
        issue="abra uma issue", guide="como contribuir", note="Efeitos no estilo do HDRP, escritos para URP. Sem código do HDRP; sem vínculo com a Unity.",
        back="todas as páginas", prev="antes", next="depois"),
}
FONTS = ("https://fonts.googleapis.com/css2?family=Literata:ital,opsz,wght@0,7..72,400;0,7..72,700;1,7..72,400"
         "&family=Shantell+Sans:wght@400;700&family=IBM+Plex+Mono&display=swap")


def render(markdown):
    body = json.dumps({"text": markdown, "mode": "markdown"}).encode()
    out = subprocess.run(["gh", "api", "markdown", "--input", "-"], input=body, capture_output=True, check=True)
    return out.stdout.decode("utf-8")


def asset(root, name):
    # The content's fingerprint in the address: a browser never mixes a new page with an old file it had kept.
    with open(f"assets/{name}", "rb") as f:
        return f"{root}assets/{name}?v={hashlib.sha1(f.read()).hexdigest()[:8]}"


def address(path):
    # The front page and en/index.html show the same thing: both point search engines at the root.
    return SITE + ("" if path in ("index.html", "en/index.html") else path)


def head(lang, key, path, other_path):
    title, description = SEO[lang][key]
    en, pt = (path, other_path) if lang == "en" else (other_path, path)
    data = {"@context": "https://schema.org", "@type": "TechArticle", "headline": title, "description": description,
            "inLanguage": TEXT[lang]["lang"], "url": address(path), "image": SITE + "assets/colonnade.png",
            "about": ["Unity", "Universal Render Pipeline", "volumetric fog", "volumetric clouds"],
            "author": {"@type": "Person", "name": "nakatimat", "url": "https://github.com/nakatimat"},
            "license": "https://opensource.org/license/mit"}
    lines = [f"<title>{html.escape(title)}</title>",
             f'<meta name="description" content="{html.escape(description)}">',
             f'<link rel="canonical" href="{address(path)}">',
             f'<link rel="alternate" hreflang="en" href="{address(en)}">',
             f'<link rel="alternate" hreflang="pt-BR" href="{address(pt)}">',
             f'<link rel="alternate" hreflang="x-default" href="{address(en)}">',
             '<meta property="og:type" content="article">',
             f'<meta property="og:title" content="{html.escape(title)}">',
             f'<meta property="og:description" content="{html.escape(description)}">',
             f'<meta property="og:url" content="{address(path)}">',
             f'<meta property="og:image" content="{SITE}assets/colonnade.png">',
             '<meta name="twitter:card" content="summary_large_image">',
             f'<script type="application/ld+json">{json.dumps(data, ensure_ascii=False)}</script>']
    if GOOGLE_VERIFICATION:
        lines.append(f'<meta name="google-site-verification" content="{GOOGLE_VERIFICATION}">')
    return "\n".join(lines)


def page(lang, key, path, other_path, body, root, other_link, extra=""):
    t = TEXT[lang]
    home = f"{root}index.html" if lang == "en" else f"{root}pt/index.html"
    here, there = ("English", "Português") if lang == "en" else ("Português", "English")
    pair = f'<b>{here}</b><a href="{other_link}" hreflang="{t["other"]}">{there}</a>'
    switch = f'<div class="lang" aria-label="language">{pair}</div>'
    return f"""<!doctype html>
<html lang="{t['lang']}">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
{head(lang, key, path, other_path)}
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin><link rel="stylesheet" href="{FONTS}">
<link rel="stylesheet" href="{asset(root, 'style.css')}">
</head>
<body>
<header class="bar"><div><a class="name" href="{home}">{t['title']}</a><a href="{home}">{t['back']}</a><a href="{REPO}">{t['code']}</a><a href="{REPO}/wiki">wiki</a>{switch}</div></header>
<div class="page">
{body}
<footer>{t['note']} MIT.</footer>
</div>
<script src="{asset(root, 'draw.js')}"></script><script src="{asset(root, 'sky.js')}"></script><script src="{asset(root, 'sketches.js')}"></script>{extra}
</body>
</html>
"""


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


published = []
for lang, chapters in CHAPTERS.items():
    t = TEXT[lang]
    pages = []
    for wiki_name, slug, demo in chapters:
        source = open(f"{WIKI}/{wiki_name}.md", encoding="utf-8").read().replace("\r\n", "\n")
        source = source.rsplit("\n---\n", 1)[0]          # the wiki's own previous/next line
        summary = re.search(r"^> \*\*[^*]+\*\* (.+)$", source, re.M).group(1)
        number = slug[:2].lstrip("0")
        name = wiki_name.split(".-", 1)[1].replace("-", " ")
        for other_wiki, other_slug, _ in chapters:
            source = source.replace(f"]({other_wiki})", f"]({other_slug}.html)")
        pages.append((slug, f"{number}. {name}", summary, demo, source))

    for i, (slug, title, summary, demo, source) in enumerate(pages):
        content = render(re.sub(r"^> \*\*[^*]+\*\* .+$", "", source, count=1, flags=re.M))
        content = re.sub(r'<pre lang="mermaid"[^>]*><code>(.*?)</code></pre>', r'<div class="mermaid">\1</div>', content, flags=re.S)
        content = re.sub(r'<div class="highlight highlight-source-mermaid"[^>]*><pre[^>]*>(.*?)</pre></div>',
                         lambda m: '<div class="mermaid">' + re.sub(r"</?span[^>]*>", "", m.group(1)) + "</div>", content, flags=re.S)
        play = (f'<section class="play"><h2 class="hand">{t["try_"]}</h2>' + "".join(f'<div data-sketch="{d}"></div>' for d in demo) + "</section>") if demo else ""
        before = f'<a href="{pages[i-1][0]}.html">← {t["prev"]}: {html.escape(pages[i-1][1])}</a>' if i else "<span></span>"
        after = f'<a href="{pages[i+1][0]}.html">{t["next"]}: {html.escape(pages[i+1][1])} →</a>' if i + 1 < len(pages) else "<span></span>"
        nav = "".join(f'<a class="{"on" if s == slug else ""}" href="{s}.html">{html.escape(n)}</a>' for s, n, *_ in pages)
        body = (f'<div class="chapter"><aside>{nav}</aside><article><h1>{html.escape(title)}</h1><p class="lede">{html.escape(summary)}</p>{content}'
                f'<nav class="pager">{before}{after}</nav></article>{play}</div>')
        scripts = """
<script>window.MathJax={tex:{inlineMath:[['$','$']],displayMath:[['$$','$$']]}};</script>
<script src="https://cdn.jsdelivr.net/npm/mathjax@3/es5/tex-chtml.js" async></script>
<script type="module">import m from "https://cdn.jsdelivr.net/npm/mermaid@11/dist/mermaid.esm.min.mjs"; m.initialize({theme:"neutral", look:"handDrawn", fontFamily:"Shantell Sans"});</script>"""
        other = f"../{t['other']}/{CHAPTERS[t['other']][i][1]}.html"
        other_slug = CHAPTERS[t["other"]][i][1]
        write(f"{lang}/{slug}.html", page(lang, slug, f"{lang}/{slug}.html", f"{t['other']}/{other_slug}.html", body, "../", other, scripts))
        published.append(f"{lang}/{slug}.html")

    def cover(root, folder):
        toc = "".join(f'<li><div><a href="{folder}{s}.html">{html.escape(n.split(". ", 1)[1])}</a><span>{html.escape(x)}</span></div></li>'
                      for s, n, x, *_ in pages)
        return (f'<section class="masthead"><div><p class="kicker">{t["kicker"]}</p><h1>{t["shout"]}</h1></div>'
                f'<div><p class="lede">{t["sub"]}</p><p>{t["hello"]}</p></div></section>'
                f'<div data-sketch="sky"></div>'
                f'<h2 class="hand">{t["chapters"]}</h2><ol class="toc">{toc}</ol>'
                f'<h2 class="hand">{t["more"]}</h2><div class="two"><div data-sketch="stir"></div><div data-sketch="march"></div></div>'
                f'<div class="two"><figure class="photo"><img src="{root}assets/colonnade.png" alt="{t["alt"]}"><figcaption>{t["photo"]}</figcaption></figure>'
                f'<div><h2 class="hand">{t["join"]}</h2><p>{t["join_text"]}</p>'
                f'<p><a href="{REPO}/fork">fork</a> · <a href="{REPO}/issues/new">{t["issue"]}</a> · <a href="{REPO}/blob/main/CONTRIBUTING.md">{t["guide"]}</a></p></div></div>')

    write(f"{lang}/index.html", page(lang, "index", f"{lang}/index.html", f"{t['other']}/index.html", cover("../", ""), "../", f"../{t['other']}/index.html"))
    if lang == "en":
        write("index.html", page(lang, "index", "index.html", "pt/index.html", cover("", "en/"), "", "pt/index.html"))
        published.append("index.html")
    else:
        published.append("pt/index.html")
urls = "".join(f"<url><loc>{address(path)}</loc></url>\n" for path in published)
write("sitemap.xml", f'<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n{urls}</urlset>\n')
print("built", len(published), "pages")
