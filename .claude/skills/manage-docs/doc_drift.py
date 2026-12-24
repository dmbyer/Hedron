#!/usr/bin/env python3
"""Doc-drift gate: mechanical checks that docs still match the branch.

Run from the repo root before the code-review gate (and after sync-roadmap):

    python .claude/skills/manage-docs/doc_drift.py            # diff vs merge-base with master
    python .claude/skills/manage-docs/doc_drift.py --base REF # diff vs another ref

It compares the working tree (commits + uncommitted + untracked) against the base and reports:

  1. LINKS     dangling local Markdown links anywhere in docs/, .claude/, content/, CLAUDE.md, README.md
  2. SYMBOLS   C# types/members the diff removed that no longer exist in code but are still named in
               living docs, .claude/ tooling, or code comments
  3. PATHS     files the diff deleted or renamed whose old name is still mentioned in living docs
  4. FLOWS     flow files the slice's plan lists under "Flows introduced or modified" that the diff
               never touched (read from the plan even if sync-roadmap already deleted it)
  5. CATALOGS  generated reference catalogs that differ from what gen_catalogs.py writes (CRLF ignored)

History is exempt: docs/roadmap/completed/, docs/roadmap/done.md, docs/archive/ and
docs/implementation-plans/ may name what no longer exists. Exit code 0 = clean, 1 = findings.
It is a mechanical net, not a review: a clean run says nothing about whether prose is still true.
"""
import argparse
import os
import re
import subprocess
import sys

sys.dont_write_bytecode = True  # the gate must not leave __pycache__ in the tree it inspects
import gen_catalogs

DOC_ROOTS = ("docs", ".claude", "content")
DOC_FILES = ("CLAUDE.md", "README.md")
# Template links resolve from their destination; in-flight plans may link files their slice will create.
LINK_SKIP = (".claude/skills/manage-docs/templates/", "docs/implementation-plans/")
HISTORY = ("docs/roadmap/completed/", "docs/roadmap/done.md", "docs/archive/", "docs/implementation-plans/")
MAX_PER_GROUP = 25
PLAN_DIR = "docs/implementation-plans"

DECL_TYPE = re.compile(r"\b(?:class|record|struct|interface|enum)\s+([A-Z]\w+)")
DECL_MEMBER = re.compile(r"\b(?:public|internal|protected|private)\b[^=;(){}]*?\b([A-Z]\w+)\s*(?:[({<]|=>)")
WORD = re.compile(r"[A-Za-z_]\w*")
LINK = re.compile(r"\]\(([^)#\s]+)")


def git(*args):
    return subprocess.run(["git", *args], capture_output=True, text=True, encoding="utf-8",
                          errors="replace", check=True).stdout


def norm(p):
    return p.replace("\\", "/")


def resolve_base(base):
    if base:
        return git("rev-parse", base).strip()
    for ref in ("origin/master", "master"):
        try:
            return git("merge-base", "HEAD", ref).strip()
        except subprocess.CalledProcessError:
            continue
    sys.exit("doc_drift: cannot find master; pass --base")


def tree_files():
    return [norm(f) for f in git("ls-files", "-co", "--exclude-standard").splitlines()]


def read(path):
    try:
        with open(path, encoding="utf-8", errors="replace") as fh:
            return fh.read()
    except OSError:
        return ""


def is_doc(path):
    return path.endswith(".md") and (path in DOC_FILES or path.startswith(tuple(r + "/" for r in DOC_ROOTS)))


def living(path):
    return not path.startswith(HISTORY)


def compound(name):
    """Identifiers distinctive enough to grep: CamelCase with 2+ humps, or with digits/underscores."""
    return len(name) >= 6 and (sum(c.isupper() for c in name) >= 2 or "_" in name or any(c.isdigit() for c in name))


def check_links(docs):
    out = []
    for f in docs:
        if f.startswith(LINK_SKIP):
            continue
        for n, line in enumerate(read(f).splitlines(), 1):
            for t in LINK.findall(line):
                if t.startswith(("http:", "https:", "mailto:", "#")) or "<" in t:
                    continue
                target = os.path.normpath(os.path.join(os.path.dirname(f), t.split("#")[0]))
                if not os.path.exists(target):
                    out.append(f"{f}:{n} -> {t}")
    return out


def removed_identifiers(base):
    names = set()
    for line in git("diff", "--unified=0", base, "--", "*.cs").splitlines():
        if line.startswith("-") and not line.startswith("---"):
            body = line[1:]
            names.update(DECL_TYPE.findall(body))
            names.update(DECL_MEMBER.findall(body))
    return {n for n in names if compound(n)}


def check_symbols(base, files, docs):
    candidates = removed_identifiers(base)
    if not candidates:
        return []
    code_words, comment_hits = set(), []
    for f in (f for f in files if f.endswith(".cs")):
        for n, line in enumerate(read(f).splitlines(), 1):
            s = line.strip()
            words = set(WORD.findall(s)) & candidates
            if not words:
                continue
            if s.startswith(("//", "*", "/*")):
                comment_hits.extend((w, f"{f}:{n}") for w in words)
            else:
                code_words |= words
    vanished = candidates - code_words
    out = [f"{w}  (comment)  {where}" for w, where in comment_hits if w in vanished]
    for f in (d for d in docs if living(d)):
        for n, line in enumerate(read(f).splitlines(), 1):
            for w in set(WORD.findall(line)) & vanished:
                out.append(f"{w}  {f}:{n}")
    return sorted(out)


def check_paths(base, files, docs):
    gone = []
    for line in git("diff", "--name-status", "-M", base).splitlines():
        parts = line.split("\t")
        if parts[0].startswith(("D", "R")):
            gone.append(norm(parts[1]))
    present = {os.path.basename(f) for f in files if os.path.exists(f)}
    names = {os.path.basename(p) for p in gone if os.path.basename(p) not in present
             and not p.startswith("docs/implementation-plans/")}  # a deleted plan is caught by LINKS
    out = []
    for f in (d for d in docs if living(d)):
        for n, line in enumerate(read(f).splitlines(), 1):
            for name in names:
                if re.search(r"(?<![\w.-])" + re.escape(name) + r"(?![\w-])", line):
                    out.append(f"{name}  {f}:{n}")
    return sorted(out)


def in_base(base, path):
    return subprocess.run(["git", "cat-file", "-e", f"{base}:{path}"], capture_output=True).returncode == 0


def plan_texts(base, forced):
    """The slice's own plan: created or deleted since base (a plan merely edited belongs to another
    in-flight slice). Read from the tree, or from just before sync-roadmap deleted it."""
    if forced:
        yield norm(forced), read(forced)
        return
    paths = {norm(p) for p in git("log", "--name-only", "--format=", f"{base}..HEAD", "--",
                                   "docs/implementation-plans/").splitlines() if p.strip()}
    paths |= {norm(l.split("\t")[-1]) for l in git("diff", "--name-status", base, "--",
                                                   "docs/implementation-plans/").splitlines() if l}
    paths |= {norm(p) for p in git("ls-files", "-o", "--exclude-standard", "--",
                                   "docs/implementation-plans/").splitlines() if p.strip()}
    for p in sorted(paths):
        if p.endswith("README.md") or not p.endswith(".md"):
            continue
        if os.path.exists(p) and in_base(base, p):
            continue  # edited, not created or deleted: another slice's plan
        if os.path.exists(p):
            yield p, read(p)
            continue
        last = git("rev-list", "-1", f"{base}..HEAD", "--", p).strip()
        for ref in ([f"{last}^"] if last else []) + ["HEAD"]:
            try:
                yield p, git("show", f"{ref}:{p}")
                break
            except subprocess.CalledProcessError:
                continue


UNCHANGED = re.compile(r"\bunchanged\b|\buntouched\b|not modified|no change|no other flow|\*\*none\b", re.I)


def check_flows(base, forced):
    changed = {norm(l) for l in git("diff", "--name-only", base).splitlines()}
    changed |= {norm(l) for l in git("ls-files", "-o", "--exclude-standard").splitlines()}
    out = set()
    for plan, text in plan_texts(base, forced):
        m = re.search(r"^##\s+Flows introduced or modified\b[^\n]*$(.*?)(?=^##\s)", text + "\n## ", re.M | re.S)
        if not m:
            continue
        negated = False  # a lead-in such as "None. Exercised unchanged:" covers the bullets under it
        for line in m.group(1).splitlines():
            bullet = line.lstrip().startswith(("-", "*", "+")) and not line.lstrip().startswith("**")
            if not bullet and line.strip():
                negated = bool(UNCHANGED.search(line))
            if negated or UNCHANGED.search(line):
                continue
            for t in LINK.findall(line):
                if "flows/flow-" not in t:
                    continue
                target = norm(os.path.normpath(os.path.join(PLAN_DIR, t.split("#")[0])))  # plans link from here
                if target not in changed:
                    out.add(f"{target}  (listed in {plan})")
    return sorted(out)


def check_catalogs():
    # A catalog without the generated header is still hand-written.
    return [f"{gen_catalogs.OUTPUT_DIR}/{n}.md" for n in gen_catalogs.CATALOGS
            if gen_catalogs.is_generated(n) and gen_catalogs.is_stale(n)]


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--base", help="ref to diff against (default: merge-base with master)")
    ap.add_argument("--plan", help="plan file whose flow list to check (default: the plan created or "
                                   "deleted since base)")
    args = ap.parse_args()
    os.chdir(git("rev-parse", "--show-toplevel").strip())
    base = resolve_base(args.base)
    files = tree_files()
    docs = [f for f in files if is_doc(f) and os.path.exists(f)]
    groups = [
        ("LINKS", "dangling local links - repoint or remove", check_links(docs)),
        ("SYMBOLS", "removed C# names still referenced - update the prose or comment", check_symbols(base, files, docs)),
        ("PATHS", "deleted/renamed files still mentioned - repoint the mention", check_paths(base, files, docs)),
        ("FLOWS", "plan lists these flows but the diff never touched them - update body + mermaid, or fix the plan's list",
         check_flows(base, args.plan)),
        ("CATALOGS", f"generated catalogs differ from the code - run {gen_catalogs.COMMAND}", check_catalogs()),
    ]
    total = 0
    for name, hint, items in groups:
        total += len(items)
        print(f"{name}: {len(items)}" + (f" - {hint}" if items else ""))
        for item in items[:MAX_PER_GROUP]:
            print(f"  {item}")
        if len(items) > MAX_PER_GROUP:
            print(f"  ... {len(items) - MAX_PER_GROUP} more")
    print(f"doc_drift vs {base[:9]}: {'clean' if not total else f'{total} finding(s)'}")
    return 1 if total else 0


if __name__ == "__main__":
    sys.exit(main())
