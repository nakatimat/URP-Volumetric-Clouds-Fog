"""Builds the site from the wiki pages. Usage: python build.py <folder of the wiki repository>. Needs the GitHub CLI (gh)."""
import hashlib, html, json, re, subprocess, sys

WIKI = sys.argv[1]
REPO = "https://github.com/nakatimat/URP-Volumetric-Clouds-Fog"
CHAPTERS = {
    "en": [("1.-Overview", "01-overview", ["march"]), ("2.-Noise", "02-noise", ["worley", "coverage"]), ("3.-Clouds", "03-clouds", ["sky"]),
           ("4.-Fog-and-sun-rays", "04-fog", ["beer", "slices"]), ("5.-Shadows-and-transparents", "05-shadows", ["island", "glass"]),
           ("6.-Problems-and-fixes", "06-problems", [])],
    "pt": [("1.-Visão-geral", "01-visao-geral", ["march"]), ("2.-Ruídos", "02-ruidos", ["worley", "coverage"]), ("3.-Nuvens", "03-nuvens", ["sky"]),
           ("4.-Névoa-e-raios-de-sol", "04-nevoa", ["beer", "slices"]), ("5.-Sombras-e-transparentes", "05-sombras", ["island", "glass"]),
           ("6.-Problemas-e-correções", "06-problemas", [])],
}
TEXT = {
    "en": dict(lang="en", other="pt", shout="Bring Unity HDRP into <mark>your URP project!</mark>", kicker="technical document: volumetric clouds and fog", other_name="em português", code="code", try_="Try it",
        title="Clouds and fog in URP · technical document",
        sub="Technical document on how volumetric clouds and fog were built for Unity 6, with interactive simulations.",
        hello="The simulations run in the browser. The sky below gathers the whole technique in one picture; the chapters explain each part.",
        margin="drag on the sky!",
        chapters="Chapters", more="More simulations", photo="The real thing, in Unity",
        join="How to contribute",
        join_text="The code is open, under the MIT license. Forks, fixes, improvements and reports of confusing passages are welcome.",
        issue="open an issue", guide="how to contribute", note="Effects in the style of HDRP, written for URP. No HDRP code; not affiliated with Unity.",
        back="all pages", prev="before", next="next"),
    "pt": dict(lang="pt-BR", other="en", shout="Traga o HDRP da Unity <mark>para o seu projeto URP!</mark>", kicker="documento técnico: nuvens e névoa volumétricas", other_name="in English", code="código", try_="Experimente",
        title="Nuvens e névoa na URP · documento técnico",
        sub="Documento técnico de como foram feitas nuvens e névoa volumétricas para a Unity 6, com simulações interativas.",
        hello="As simulações rodam no navegador. O céu abaixo reúne a técnica inteira numa única imagem; os capítulos explicam cada parte.",
        margin="arraste no céu!",
        chapters="Capítulos", more="Mais simulações", photo="O de verdade, na Unity",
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


def page(lang, title, body, root, other_link, extra=""):
    t = TEXT[lang]
    home = f"{root}index.html" if lang == "en" else f"{root}pt/index.html"
    here, there = ("English", "Português") if lang == "en" else ("Português", "English")
    pair = [f"<b>{here}</b>", f'<a href="{other_link}" hreflang="{t["other"]}">{there}</a>']
    switch = f'<div class="lang" aria-label="language">{"".join(pair if lang == "pt" else pair)}</div>'
    return f"""<!doctype html>
<html lang="{t['lang']}">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>{html.escape(title)}</title>
<meta name="description" content="{html.escape(t['sub'])}">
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
        write(f"{lang}/{slug}.html", page(lang, f"{title} · {t['title']}", body, "../", other, scripts))

    def cover(root, folder):
        toc = "".join(f'<li><div><a href="{folder}{s}.html">{html.escape(n.split(". ", 1)[1])}</a><span>{html.escape(x)}</span></div></li>'
                      for s, n, x, *_ in pages)
        return (f'<section class="masthead"><div><p class="kicker">{t["kicker"]}</p><h1>{t["shout"]}</h1></div>'
                f'<div><p class="lede">{t["sub"]}</p><p>{t["hello"]}</p></div></section>'
                f'<div data-sketch="sky"></div>'
                f'<h2 class="hand">{t["chapters"]}</h2><ol class="toc">{toc}</ol>'
                f'<h2 class="hand">{t["more"]}</h2><div class="two"><div data-sketch="march"></div><div data-sketch="island"></div></div>'
                f'<div class="two"><figure class="photo"><img src="{root}assets/colonnade.png" alt=""><figcaption>{t["photo"]}</figcaption></figure>'
                f'<div><h2 class="hand">{t["join"]}</h2><p>{t["join_text"]}</p>'
                f'<p><a href="{REPO}/fork">fork</a> · <a href="{REPO}/issues/new">{t["issue"]}</a> · <a href="{REPO}/blob/main/CONTRIBUTING.md">{t["guide"]}</a></p></div></div>')

    write(f"{lang}/index.html", page(lang, t["title"], cover("../", ""), "../", f"../{t['other']}/index.html"))
    if lang == "en":
        write("index.html", page(lang, t["title"], cover("", "en/"), "", "pt/index.html"))
print("built")
