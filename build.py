"""Builds the site from the wiki pages. Usage: python build.py <folder of the wiki repository>. Needs the GitHub CLI (gh)."""
import html, json, re, subprocess, sys

WIKI = sys.argv[1]
REPO = "https://github.com/nakatimat/URP-Volumetric-Clouds-Fog"
CHAPTERS = {
    "en": [("1.-Overview", "01-overview", None), ("2.-Noise", "02-noise", "coverage"), ("3.-Clouds", "03-clouds", "beer"),
           ("4.-Fog-and-sun-rays", "04-fog", "slices"), ("5.-Shadows-and-transparents", "05-shadows", None),
           ("6.-Problems-and-fixes", "06-problems", None)],
    "pt": [("1.-Visão-geral", "01-visao-geral", None), ("2.-Ruídos", "02-ruidos", "coverage"), ("3.-Nuvens", "03-nuvens", "beer"),
           ("4.-Névoa-e-raios-de-sol", "04-nevoa", "slices"), ("5.-Sombras-e-transparentes", "05-sombras", None),
           ("6.-Problemas-e-correções", "06-problemas", None)],
}
TEXT = {
    "en": dict(lang="en", other="pt", other_name="Português", book="The book", code="Code", join="Contribute", try_="Try it",
               lead="Volumetric clouds and fog for Unity 6 + URP, written from scratch. See how they work inside, play with the ideas and take the code.",
               read="Read the book", get="Get the code", chapters="Chapters", lab="Play with the ideas",
               note="HDRP-style effects written for URP. No HDRP code; not affiliated with Unity.", contents="Contents",
               join_text="Fork it, study it, break it and make it better. Issues and pull requests are welcome, beginners included."),
    "pt": dict(lang="pt-BR", other="en", other_name="English", book="O livro", code="Código", join="Contribuir", try_="Experimente",
               lead="Nuvens e névoa volumétricas para Unity 6 + URP, escritas do zero. Veja como funcionam por dentro, brinque com as ideias e leve o código.",
               read="Ler o livro", get="Pegar o código", chapters="Capítulos", lab="Brinque com as ideias",
               note="Efeitos no estilo do HDRP escritos para URP. Sem código do HDRP; sem vínculo com a Unity.", contents="Sumário",
               join_text="Faça um fork, estude, quebre e melhore. Issues e pull requests são bem-vindos, inclusive de iniciantes."),
}


def render(markdown):
    body = json.dumps({"text": markdown, "mode": "markdown"}).encode()
    out = subprocess.run(["gh", "api", "markdown", "--input", "-"], input=body, capture_output=True, check=True)
    return out.stdout.decode("utf-8")


def page(lang, title, body, root, other_link, scripts=""):
    t = TEXT[lang]
    return f"""<!doctype html>
<html lang="{t['lang']}">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>{html.escape(title)}</title>
<meta name="description" content="{html.escape(t['lead'])}">
<link rel="stylesheet" href="{root}assets/style.css">
</head>
<body>
<header class="top"><b><a href="{root}{'index.html' if lang == 'en' else 'pt/index.html'}">☁ URP Clouds &amp; Fog</a></b>
<a href="{REPO}">{t['code']}</a><a href="{REPO}/wiki">Wiki</a><a href="{other_link}">{t['other_name']}</a></header>
{body}
<footer>{t['note']}<br><a href="{REPO}">GitHub</a> · MIT</footer>
<script src="{root}assets/demos.js"></script>{scripts}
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
        content = render(source)
        content = re.sub(r'<pre lang="mermaid"[^>]*><code>(.*?)</code></pre>', r'<div class="mermaid">\1</div>', content, flags=re.S)
        content = re.sub(r'<div class="highlight highlight-source-mermaid"[^>]*><pre[^>]*>(.*?)</pre></div>',
                         lambda m: '<div class="mermaid">' + re.sub(r"</?span[^>]*>", "", m.group(1)) + "</div>", content, flags=re.S)
        if demo:
            content += f'<h2>{t["try_"]}</h2><div class="demo" data-demo="{demo}"></div>'
        nav = "".join(f'<a class="{"on" if s == slug else ""}" href="{s}.html">{html.escape(n)}</a>' for s, n, *_ in pages)
        before = f'<a href="{pages[i-1][0]}.html">← {html.escape(pages[i-1][1])}</a>' if i else "<span></span>"
        after = f'<a href="{pages[i+1][0]}.html">{html.escape(pages[i+1][1])} →</a>' if i + 1 < len(pages) else "<span></span>"
        body = (f'<div class="book"><aside><a href="index.html">{t["contents"]}</a>{nav}</aside>'
                f'<article><h1>{html.escape(title)}</h1>{content}<nav class="pager">{before}{after}</nav></article></div>')
        scripts = """
<script>window.MathJax={tex:{inlineMath:[['$','$']],displayMath:[['$$','$$']]}};</script>
<script src="https://cdn.jsdelivr.net/npm/mathjax@3/es5/tex-chtml.js" async></script>
<script type="module">import m from "https://cdn.jsdelivr.net/npm/mermaid@11/dist/mermaid.esm.min.mjs"; m.initialize({theme:"dark"});</script>"""
        other = f"../{t['other']}/{CHAPTERS[t['other']][i][1]}.html"
        write(f"{lang}/{slug}.html", page(lang, f"{title} · URP Clouds & Fog", body, "../", other, scripts))

    def cover(root, folder):
        cards = "".join(f'<a class="card" href="{folder}{s}.html"><h3>{html.escape(n)}</h3><span>{html.escape(x)}</span></a>'
                        for s, n, x, *_ in pages)
        return (f'<section class="hero"><div><h1>BRING UNITY HDRP INTO<br>YOUR URP PROJECT!</h1><p>{t["lead"]}</p>'
                f'<a class="button" href="{folder}{pages[0][0]}.html">{t["read"]}</a><a class="button alt" href="{REPO}">{t["get"]}</a></div></section>'
                f'<main class="wide"><h2>{t["chapters"]}</h2><div class="cards">{cards}</div>'
                f'<h2>{t["lab"]}</h2><div class="demo" data-demo="coverage"></div><div class="demo" data-demo="beer"></div>'
                f'<div class="demo" data-demo="slices"></div><p><img src="{root}assets/interior.png" alt=""></p>'
                f'<h2>{t["join"]}</h2><p>{t["join_text"]}</p><p><a class="button" href="{REPO}/fork">Fork</a>'
                f'<a class="button alt" href="{REPO}/blob/main/CONTRIBUTING.md">{t["join"]}</a></p></main>')

    write(f"{lang}/index.html", page(lang, f"{t['book']} · URP Clouds & Fog", cover("../", ""), "../", f"../{t['other']}/index.html"))
    if lang == "en":
        write("index.html", page(lang, "URP Volumetric Clouds & Fog", cover("", "en/"), "", "pt/index.html"))
print("built")
