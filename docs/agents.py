"""Adds plain Markdown versions of the pages and an llms.txt, so AI agents can read the docs without the HTML."""

import re
import shutil
import tomllib
from collections.abc import Iterator
from pathlib import Path

DOCS = Path(__file__).resolve().parent
CONTENT, SITE = DOCS / "content", DOCS / "site"
INTRO = """All pages are also available as Markdown under the same address with the ending .md. \
Mods for this game contain no code. They are Unity assets built with the game's SDK."""


def pages(nav: list | str, section: str = "") -> Iterator[tuple[str, str]]:
    """The section and path of every page, in the order of the navigation."""
    if isinstance(nav, str):
        yield section, nav
        return
    for entry in nav:
        if isinstance(entry, str):
            yield section, entry
            continue
        for title, child in entry.items():
            yield from pages(child, section or (title if isinstance(child, list) else ""))


def describe(markdown: str) -> tuple[str, str]:
    """The title and the first sentence of a page."""
    title = re.search(r"^# (.+)$", markdown, re.M)[1]
    plain = re.sub(r"(?<!!)\[([^\]]+)\]\([^)]*\)", r"\1", markdown)
    text = next((" ".join(block.split()) for block in plain.split("\n\n")[1:] if re.match(r"\w", block)), "")
    return title, re.split(r"(?<=\.) (?=[A-Z])", text)[0].rstrip(":")


def main() -> None:
    project = tomllib.loads((DOCS / "zensical.toml").read_text(encoding="utf-8"))["project"]
    lines = [f"# {project['site_name']}", "", f"> {project['site_description']}", "", INTRO]
    current = None
    for section, path in pages(project["nav"]):
        source, html = CONTENT / path, (SITE / path).with_suffix(".html")
        shutil.copyfile(source, SITE / path)
        link = f'<link rel="alternate" type="text/markdown" href="{Path(path).name}">'
        html.write_text(html.read_text(encoding="utf-8").replace("</head>", f"{link}</head>", 1), encoding="utf-8")

        if section != current:
            lines += ["", f"## {section or 'Start'}", ""]
            current = section
        title, summary = describe(source.read_text(encoding="utf-8"))
        lines.append(f"- [{title}]({project['site_url']}{path}): {summary}")
    (SITE / "llms.txt").write_text("\n".join([*lines, ""]), encoding="utf-8")


if __name__ == "__main__":
    main()
