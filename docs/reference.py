"""Writes the modding reference pages from the docstrings and tooltips of the SDK."""

import re
from collections.abc import Iterator
from dataclasses import dataclass, field
from pathlib import Path

import tree_sitter_c_sharp
from tree_sitter import Language, Node, Parser

SDK = Path(__file__).resolve().parent.parent / "Packages" / "org.mhkose.sdk"
OUT = Path(__file__).resolve().parent / "content" / "reference"
PARSER = Parser(Language(tree_sitter_c_sharp.language()))

GAME_ONLY = {"GameConfig", "BuiltinContentCatalog", "AttractSettings"}
SHARED_BASE = "ContentDefinition"
PAGES = {
    "Definitions": "Assets that describe a piece of content. Create them with `Create > MHK` in the Project window.",
    "Powerups": "Components for the prefabs of a powerup, and the item boxes that hand powerups out.",
    "Track": "Components for track scenes.",
    "Effects": "Small components that make a model move, blink or sound. They work on any prefab and in track scenes.",
    "Karts and Cosmetics": "Components for kart models, hats and capes.",
}
COMMON_TYPES = {
    "float": "Number", "int": "Whole number", "bool": "On or off", "string": "Text", "GameObject": "Prefab or object",
    "AudioClip": "Sound", "Texture2D": "Texture", "Vector2": "X, Y", "Vector3": "X, Y, Z", "Color": "Colour",
    "AnimationCurve": "Curve", "LayerMask": "Layers",
}


@dataclass(slots=True)
class Field:
    name: str
    type: str
    default: str
    text: str
    limits: str
    header: str


@dataclass(slots=True)
class Type:
    name: str
    kind: str
    base: str
    summary: str
    menu: str
    asset_menu: str
    serializable: bool
    fields: list[Field] = field(default_factory=list)
    members: list[tuple[str, str]] = field(default_factory=list)


def text(node: Node | None) -> str:
    return node.text.decode() if node and node.text else ""


def nicify(name: str) -> str:
    """Spells a field name the way the Inspector does."""
    words = re.sub(r"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ", name)
    return words[:1].upper() + words[1:]


def string_value(node: Node, constants: dict[str, str]) -> str:
    """Evaluates a string literal, a constant's name or a concatenation of them."""
    if node.type == "binary_expression":
        return "".join(string_value(child, constants) for child in node.named_children)
    if node.type == "identifier":
        return constants.get(text(node), "")
    literal = re.fullmatch(r'\$?"(.*)"', text(node), re.S)
    return re.sub(r"\\(.)", r"\1", literal[1]) if literal else ""


def attributes(node: Node) -> dict[str, list[Node]]:
    found = {}
    for block in node.children:
        if block.type != "attribute_list":
            continue
        for attribute in (child for child in block.named_children if child.type == "attribute"):
            arguments = next((c for c in attribute.named_children if c.type == "attribute_argument_list"), None)
            found[text(attribute.child_by_field_name("name"))] = arguments.named_children if arguments else []
    return found


def attribute_text(found: dict[str, list[Node]], name: str, constants: dict[str, str]) -> str:
    arguments = found.get(name)
    return string_value(arguments[0].named_children[-1], constants) if arguments else ""


def summary(node: Node) -> str:
    """The summary in the doc comment above a declaration, as Markdown."""
    comment = node.prev_sibling
    if comment is None or comment.type != "documentation_comment":
        return ""
    lines = " ".join(line.strip().removeprefix("///").strip() for line in text(comment).splitlines())
    match = re.search(r"<summary>(.*?)</summary>", lines)
    if not match:
        return ""
    body = re.sub(r'<see cref="(?:[\w.]*\.)?(\w+)(?:\([^"]*\))?"\s*/>', lambda m: f"**{nicify(m[1])}**", match[1])
    body = re.sub(r'<paramref name="(\w+)"\s*/>', r"`\1`", body)
    body = re.sub(r"<c>(.*?)</c>", r"`\1`", body)
    body = re.sub(r"</?b>", "**", body)
    return " ".join(re.sub(r"</?\w+[^>]*>", "", body).split()).replace("&lt;", "<").replace("&gt;", ">").replace("&amp;", "&")


def constants_of(body: Node) -> dict[str, str]:
    values = {}
    for member in body.named_children:
        if member.type == "field_declaration" and "const" in modifiers(member):
            for name, value in declarators(member):
                if value:
                    values[name] = string_value(value, values)
    return values


def modifiers(node: Node) -> set[str]:
    return {text(child) for child in node.children if child.type == "modifier"}


def declarators(member: Node) -> Iterator[tuple[str, Node | None]]:
    declaration = next(child for child in member.named_children if child.type == "variable_declaration")
    for child in declaration.named_children:
        if child.type == "variable_declarator":
            name = child.child_by_field_name("name")
            yield text(name), next((c for c in child.named_children if c != name), None)


def limits(found: dict[str, list[Node]]) -> str:
    if arguments := found.get("Range"):
        low, high = (text(argument).rstrip("f") for argument in arguments)
        return f"{low} to {high}"
    if arguments := found.get("Min"):
        return f"{text(arguments[0]).rstrip('f')} or more"
    return ""


def default_value(value: Node | None, kind: str) -> str:
    if value is None:
        return {"bool": "off", "int": "0", "float": "0"}.get(kind, "")
    source = text(value)
    if source in ("true", "false"):
        return "on" if source == "true" else "off"
    if re.fullmatch(r"-?[\d.]+f?", source):
        return source.rstrip("f")
    if match := re.fullmatch(r"new\(([-\d.f, ]+)\)", source):
        return match[1].replace("f", "")
    if match := re.fullmatch(r'"(.+)"', source):
        return match[1]
    if match := re.fullmatch(r"\w+\.(\w+)", source):
        return {"zero": "0", "one": "1", "white": "white"}.get(match[1], nicify(match[1]))
    return ""


def read_fields(body: Node, constants: dict[str, str]) -> Iterator[Field]:
    header = ""
    for member in body.named_children:
        if member.type != "field_declaration":
            continue
        found, flags = attributes(member), modifiers(member)
        if flags & {"static", "const", "readonly"} or found.keys() & {"NonSerialized", "HideInInspector"}:
            continue
        if "public" not in flags and "SerializeField" not in found:
            continue
        header = attribute_text(found, "Header", constants) or header
        declaration = next(child for child in member.named_children if child.type == "variable_declaration")
        kind = text(declaration.child_by_field_name("type"))
        for name, value in declarators(member):
            yield Field(nicify(name), kind, default_value(value, kind), attribute_text(found, "Tooltip", constants), limits(found), header)


def read_members(body: Node) -> Iterator[tuple[str, str]]:
    for member in body.named_children:
        if member.type == "enum_member_declaration":
            name = text(member.child_by_field_name("name"))
            yield nicify(name), attribute_text(attributes(member), "Tooltip", {}) or summary(member)


def declarations(node: Node, owner: str = "") -> Iterator[tuple[str, Node]]:
    """All types below a node. Nested ones are named Owner.Name."""
    for child in node.named_children:
        name = owner
        if child.type in ("class_declaration", "struct_declaration", "enum_declaration"):
            name = f"{owner}.{text(child.child_by_field_name('name'))}".lstrip(".")
            yield name, child
        yield from declarations(child, name)


def read_types() -> dict[str, Type]:
    types: dict[str, Type] = {}
    for file in sorted((SDK / "Runtime").rglob("*.cs")):
        for name, node in declarations(PARSER.parse(file.read_bytes()).root_node):
            body = node.child_by_field_name("body")
            if body is None:
                continue
            found = attributes(node)
            constants = constants_of(body)
            bases = next((c for c in node.named_children if c.type == "base_list"), None)
            entry = types.setdefault(name, Type(name, node.type, "", "", "", "", False))
            entry.base = entry.base or (text(bases.named_children[0]) if bases else "")
            entry.summary = entry.summary or summary(node)
            entry.menu = entry.menu or attribute_text(found, "AddComponentMenu", constants)
            entry.asset_menu = entry.asset_menu or next(
                (string_value(a.named_children[-1], constants) for a in found.get("CreateAssetMenu", []) if text(a).startswith("menuName")), "")
            entry.serializable |= bool(found.keys() & {"Serializable", "System.Serializable"})
            entry.fields += read_fields(body, constants)
            entry.members += read_members(body)
    return types


def element_type(kind: str) -> str:
    """The type inside a list or array, without its namespace."""
    match = re.fullmatch(r"(?:List<(.+)>|(.+)\[\])", kind)
    return (match[1] or match[2] if match else kind).split(".")[-1]


def find_type(kind: str, owner: str, types: dict[str, Type]) -> Type | None:
    inner = element_type(kind)
    return types.get(f"{owner}.{inner}") or types.get(inner)


def all_fields(entry: Type, types: dict[str, Type]) -> list[Field]:
    parent = types.get(entry.base)
    inherited = all_fields(parent, types) if parent and parent.name != SHARED_BASE else []
    return inherited + entry.fields


def label(entry: Type) -> str:
    return entry.menu.rsplit("/", 1)[-1] if entry.menu else nicify(entry.name.replace(".", ""))


def anchor(entry: Type) -> str:
    return re.sub(r"[^a-z0-9]+", "-", label(entry).lower()).strip("-")


def link(kind: str, owner: str, types: dict[str, Type], pages: dict[str, str], page: str) -> str:
    inner = element_type(kind)
    shown = COMMON_TYPES.get(inner, nicify(inner))
    entry = find_type(kind, owner, types)
    if entry and entry.name in pages:
        target = "" if pages[entry.name] == page else f"{pages[entry.name]}.md"
        shown = f"[{label(entry)}]({target}#{anchor(entry)})"
    return f"List of {shown}" if inner != kind.split(".")[-1] else shown


def escape(value: str) -> str:
    return value.replace("|", "\\|").replace("<", "&lt;").replace("*", "\\*")


def write_type(entry: Type, types: dict[str, Type], pages: dict[str, str], page: str) -> str:
    title = "Fields of every definition" if entry.name == SHARED_BASE else label(entry)
    lines = [f"## {title} {{ #{anchor(entry)} }}", "", entry.summary, ""]
    if entry.menu:
        lines += [f"`Add Component > {entry.menu.replace('/', ' > ')}`", ""]
    if entry.asset_menu:
        lines += [f"`Create > {entry.asset_menu.replace('/', ' > ')}`", ""]
    if entry.members:
        lines += ["| Option | Meaning |", "| --- | --- |", *(f"| {name} | {escape(about)} |" for name, about in entry.members), ""]
    group = None
    for item in all_fields(entry, types):
        if group is None or item.header != group:
            if group is not None:
                lines.append("")
            if item.header:
                lines += [f"**{item.header}**", ""]
            lines += ["| Field | Type | Default | Description |", "| --- | --- | --- | --- |"]
            group = item.header
        about = escape(item.text) + (f" Range: {item.limits}." if item.limits else "")
        lines.append(f"| {item.name} | {link(item.type, entry.name, types, pages, page)} | {escape(item.default)} | {about} |")
    return "\n".join([*lines, ""])


def read_commands() -> list[tuple[str, str]]:
    commands = {}
    for file in sorted((SDK / "Editor").rglob("*.cs")):
        for _, node in declarations(PARSER.parse(file.read_bytes()).root_node):
            body = node.child_by_field_name("body")
            if body is None:
                continue
            constants = constants_of(body)
            for method in (child for child in body.named_children if child.type == "method_declaration"):
                path = attribute_text(attributes(method), "MenuItem", constants)
                about = summary(method)
                if path.startswith("MHK/") and (about or path not in commands):
                    commands[path] = about or commands.get(path) or summary(node)
    return sorted(commands.items())


def write_page(name: str, title: str, intro: str, body: list[str]) -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / f"{name}.md").write_text("\n".join([f"# {title}", "", intro, "", *body]), encoding="utf-8")


def main() -> None:
    types = read_types()
    groups: dict[str, list[Type]] = {title: [] for title in PAGES}
    for entry in types.values():
        if entry.asset_menu and entry.name not in GAME_ONLY:
            groups["Definitions"].append(entry)
        elif entry.menu:
            groups[entry.menu.split("/")[1]].append(entry)

    pages = {entry.name: slug(title) for title, entries in groups.items() for entry in entries}
    pages[SHARED_BASE] = "definitions"
    shared: list[Type] = []
    pending = [entry for entries in groups.values() for entry in entries]
    while pending:
        user = pending.pop()
        for item in all_fields(user, types):
            inner = find_type(item.type, user.name, types)
            if inner and inner.name not in pages and (inner.members or inner.serializable):
                pages[inner.name] = "types"
                shared.append(inner)
                pending.append(inner)

    missing = [f"{entry.name}: {what}" for entries in [*groups.values(), shared] for entry in entries
               for what in [*([] if entry.summary else ["summary"]), *(f.name for f in entry.fields if not f.text)]]
    for title, entries in groups.items():
        entries.sort(key=label)
        if title == "Definitions":
            entries.insert(0, types[SHARED_BASE])
        write_page(slug(title), title, PAGES[title], [write_type(e, types, pages, slug(title)) for e in entries])
    write_page("types", "Shared types", "Option lists and groups of fields that several components and definitions use.",
               [write_type(e, types, pages, "types") for e in sorted(shared, key=label)])
    commands = ["| Menu | What it does |", "| --- | --- |", *(f"| {path.replace('/', ' > ').replace('&&', '&')} | {escape(about)} |" for path, about in read_commands())]
    write_page("commands", "Editor commands", "Commands the SDK adds to Unity's MHK menu.", [*commands, ""])

    print(f"{sum(map(len, groups.values()))} definitions and components, {len(shared)} shared types, {len(commands) - 2} commands")
    if missing:
        print("Without a description:", *missing, sep="\n  ")


def slug(title: str) -> str:
    return title.lower().replace(" ", "-")


if __name__ == "__main__":
    main()
