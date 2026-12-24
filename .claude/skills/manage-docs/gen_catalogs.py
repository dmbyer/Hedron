#!/usr/bin/env python3
"""Writes the reference catalogs from the code.

    python .claude/skills/manage-docs/gen_catalogs.py [systems] [handlers] [components] [--check]

No names means all three. --check writes nothing and exits 1 if a catalog differs from the code.
The C# is read with regular expressions, so a declaration shape they do not cover is missed or
raises; there is no build step to keep in line with the solution.
"""
import argparse
import html
import posixpath
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
MARKER = "Generated; do not edit"
COMMAND = "python .claude/skills/manage-docs/gen_catalogs.py"
OUTPUT_DIR = "docs/reference"
PRIORITY_FILE = "Core/Events/HandlerPriority.cs"
# Its doc comment says it is test plumbing and kept out of the systems catalog.
EXCLUDED_INTERFACES = {"IContentFileReader"}

TYPE_DECL = re.compile(
    r"^[ \t]*(?:\[[^\]\n]*\][ \t]*)*"
    r"(?P<mods>(?:(?:public|internal|private|protected|sealed|abstract|static|partial|readonly|new|file)[ \t]+)*)"
    r"(?P<kind>record[ \t]+(?:class|struct)|class|record|struct|interface)[ \t]+"
    r"(?P<name>\w+)(?P<generics><[^>{(:]*>)?",
    re.M)
PRIORITY = re.compile(
    r"\bint\s+(?:IEventHandler<\s*(?P<event>[\w.]+)\s*>\s*\.\s*)?Priority\s*=>\s*"
    r"HandlerPriority\.(?P<tier>\w+)(?:\s*\+\s*(?P<offset>\d+))?\s*;")
HANDLED = re.compile(r"\bIEventHandler<\s*(?:[\w]+\.)*(\w+)\s*>")
CONSTANT = re.compile(r"public\s+const\s+int\s+(\w+)\s*=\s*(\d+)\s*;")


class Type:
    def __init__(self, path, kind, mods, name, generics, bases, doc, attributes, body):
        self.path, self.kind, self.mods = path, kind, mods.split()
        self.name, self.generics, self.bases = name, generics or "", bases
        self.doc, self.attributes, self.body = doc, attributes, body

    @property
    def folder(self):
        return posixpath.dirname(self.path)


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def base_list(text):
    """The base list of a declaration, given the source that follows its name."""
    depth = 0
    start = None
    for i, ch in enumerate(text):
        if ch in "(<[":
            depth += 1
        elif ch in ")>]":
            depth -= 1
        elif depth == 0:
            if ch in "{;":
                return text[start:i] if start is not None else ""
            if ch == ":" and start is None:
                start = i + 1
    return ""


def preamble(before):
    """The doc comment and attributes sitting directly above a declaration."""
    doc, attributes = [], []
    for line in reversed(before.splitlines()):
        s = line.strip()
        if s.startswith("///"):
            doc.append(s[3:].strip())
        elif s.startswith("[") or s.endswith("]"):
            attributes.append(s)
        elif not s.startswith("//"):
            break
    return " ".join(reversed(doc)), " ".join(attributes)


def types_in(folder):
    out = []
    for file in sorted((ROOT / folder).rglob("*.cs"), key=lambda p: p.as_posix()):
        rel = file.relative_to(ROOT).as_posix()
        if {"bin", "obj"} & set(rel.split("/")):
            continue
        text = read(rel)
        found = list(TYPE_DECL.finditer(text))
        for i, m in enumerate(found):
            end = found[i + 1].start() if i + 1 < len(found) else len(text)
            uncommented = re.sub(r"//[^\n]*", "", text[m.end():end])
            line_start = text.rfind("\n", 0, m.start()) + 1
            doc, attributes = preamble(text[:line_start])
            attributes += " " + text[line_start:m.start("kind")]
            out.append(Type(rel, m["kind"], m["mods"], m["name"], m["generics"],
                            base_list(uncommented), doc, attributes, uncommented))
    return out


def cref_name(cref):
    name = re.sub(r"^\w:", "", cref).split("(")[0].replace("{", "<").replace("}", ">")
    return name.split(".")[-1] if name.startswith("Hedron.") else name


def summary(doc):
    """The first sentence of the XML summary as one Markdown table cell, or a dash."""
    m = re.search(r"<summary>(.*?)</summary>", doc, re.S)
    if not m:
        return "—"
    text = m.group(1).strip()
    text = re.split(r"</?para>|<list\b|<br\s*/?>", re.sub(r"^<para>\s*", "", text))[0]

    # Code spans are set aside so that generics inside them survive tag stripping and escaping.
    spans = []

    def code(value):
        spans.append(html.unescape(value.strip()))
        return f"\0{len(spans) - 1}\0"

    text = re.sub(r'<see(?:also)?\s+cref="([^"]+)"\s*/>', lambda x: code(cref_name(x[1])), text)
    text = re.sub(r'<see(?:also)?\s+langword="([^"]+)"\s*/>', lambda x: code(x[1]), text)
    text = re.sub(r'<(?:paramref|typeparamref)\s+name="([^"]+)"\s*/>', lambda x: code(x[1]), text)
    text = re.sub(r"<c>(.*?)</c>", lambda x: code(x[1]), text)
    text = re.sub(r"</?[a-zA-Z][^>]*>", "", text)
    text = " ".join(html.unescape(text).split())
    for end in re.finditer(r"[.!?](?=\s+[A-Z(\0]|$)", text):
        if not re.search(r"\b(?:e\.g|i\.e|vs|cf)\.$", text[:end.end()]):
            text = text[:end.end()]
            break
    text = text.replace("<", "&lt;")
    text = re.sub(r"\0(\d+)\0", lambda x: f"`{spans[int(x[1])]}`", text)
    return text.replace("|", "\\|") or "—"


def link(t):
    return f"[`{t.name}{t.generics}`]({posixpath.relpath(t.path, OUTPUT_DIR)})"


def table(headers, rows):
    return ["| " + " | ".join(headers) + " |", "|" + "---|" * len(headers)] + [
        "| " + " | ".join(row) + " |" for row in rows]


def by_folder(types, headers, row):
    lines = []
    for folder in sorted({t.folder for t in types}):
        members = sorted((t for t in types if t.folder == folder), key=lambda t: (t.name, t.path))
        lines += ["", f"## {folder}", ""] + table(headers, [row(t) for t in members])
    return lines


def document(name, title, intro, lines):
    head = [f"<!-- {MARKER}. Regenerate: {COMMAND} {name} -->", f"# {title}", ""] + intro
    return "\n".join(head + lines) + "\n"


def render_systems():
    found = {}
    for t in types_in("Core"):
        if t.kind == "interface" and "public" in t.mods and t.name not in EXCLUDED_INTERFACES:
            found.setdefault((t.folder, t.name + t.generics), t)
    lines = by_folder(list(found.values()), ["Interface", "Summary"], lambda t: [link(t), summary(t.doc)])
    return document("systems", "Systems Reference", [
        "Every public interface under `Core/`, by folder. Behavior and design live in the "
        "[feature docs](../features/README.md); designs not yet built are in "
        "[`systems-planned.md`](systems-planned.md).",
    ], lines)


def render_handlers():
    source = read(PRIORITY_FILE)
    tiers, tier_rows = {}, []
    for m in CONSTANT.finditer(source):
        tiers[m[1]] = int(m[2])
        doc, _ = preamble(source[:source.rfind("\n", 0, m.start()) + 1])
        tier_rows.append([f"`{m[1]}`", m[2], summary(doc)])

    handlers = [t for folder in ("Core", "Server", "Hedron.Web") for t in types_in(folder)
                if t.kind != "interface" and "abstract" not in t.mods and HANDLED.search(t.bases)]

    def row(t):
        events = HANDLED.findall(t.bases)
        shared, per_event = None, {}
        for m in PRIORITY.finditer(t.body):
            value = tiers[m["tier"]] + int(m["offset"] or 0)
            label = f"{m['tier']} + {m['offset']}" if m["offset"] else m["tier"]
            if m["event"]:
                per_event[m["event"].split(".")[-1]] = f"{label} ({value})"
            else:
                shared = f"{label} ({value})"
        priorities = [per_event.get(e, shared) for e in events]
        if None in priorities:
            sys.exit(f"gen_catalogs: cannot read the priority of {t.name} in {t.path}")
        if len(set(priorities)) == 1:
            priority = priorities[0]
        else:
            priority = "; ".join(f"`{e}`: {p}" for e, p in zip(events, priorities))
        name = link(t) + (" (playtest worlds only)" if "/Modules/Playtest/" in t.path else "")
        return [name, ", ".join(f"`{e}`" for e in events), priority, summary(t.doc)]

    lines = ["", "## Priority tiers", "",
             "Lower runs first. Defined in [`HandlerPriority.cs`]"
             f"({posixpath.relpath(PRIORITY_FILE, OUTPUT_DIR)}).", ""]
    lines += table(["Tier", "Value", "Summary"], tier_rows)
    lines += by_folder(handlers, ["Handler", "Events", "Priority", "Summary"], row)
    return document("handlers", "Handlers Reference", [
        "Every class that implements `IEventHandler<T>`, by folder. Behavior and design live in the "
        "[feature docs](../features/README.md); designs not yet built are in "
        "[`handlers-planned.md`](handlers-planned.md).",
    ], lines)


def render_components():
    components = [t for t in types_in("Core")
                  if t.kind != "interface" and re.search(r"\bIComponent\b", t.bases)]

    def row(t):
        persisted = "yes" if re.search(r"\[[^\]]*\bPersistent\b", t.attributes) else "no"
        return [link(t), persisted, summary(t.doc)]

    lines = by_folder(components, ["Component", "Persisted", "Summary"], row)
    return document("components", "Components Reference", [
        "Every `IComponent`, by folder. Persisted means the type carries `[Persistent]`; the entity "
        "must also carry `PersistentEntity` to be saved "
        "([persistence](../architecture/06-persistence.md)). Designs not yet built are in "
        "[`components-planned.md`](components-planned.md).",
    ], lines)


CATALOGS = {"systems": render_systems, "handlers": render_handlers, "components": render_components}


def path_of(name):
    return ROOT / OUTPUT_DIR / f"{name}.md"


def current(name):
    path = path_of(name)
    return path.read_text(encoding="utf-8-sig") if path.exists() else ""


def is_stale(name):
    # Text mode folds CRLF, so a checkout with autocrlf still compares equal.
    return current(name) != CATALOGS[name]()


def is_generated(name):
    return MARKER in current(name).split("\n", 1)[0]


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("names", nargs="*", metavar="catalog", help=" | ".join(CATALOGS))
    ap.add_argument("--check", action="store_true", help="report stale catalogs, write nothing")
    args = ap.parse_args()
    unknown = [n for n in args.names if n not in CATALOGS]
    if unknown:
        ap.error(f"unknown catalog: {', '.join(unknown)}")

    stale = 0
    for name in args.names or CATALOGS:
        if args.check:
            differs = is_stale(name)
            stale += differs
            print(f"{OUTPUT_DIR}/{name}.md: {'stale' if differs else 'up to date'}")
        else:
            path_of(name).write_text(CATALOGS[name](), encoding="utf-8", newline="\n")
            print(f"wrote {OUTPUT_DIR}/{name}.md")
    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main())
