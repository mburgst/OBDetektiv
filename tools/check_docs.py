"""Check internal Markdown links, both quick starts and the preview defaults offline."""
from pathlib import Path
import posixpath
import re
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[1]
GUIDES = ("README.md", "README.en.md")


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def headings(path):
    for title in re.findall(r"^#+\s+(.+)$", read(path), re.MULTILINE):
        yield re.sub(r"[^\w\s-]", "", title.strip().lower()).replace(" ", "-")


def links(path):
    for link in re.findall(r"\]\(([^)\s]+)\)", read(path)):
        if "://" in link or link.startswith("mailto:"):
            continue
        name, _, fragment = unquote(link).partition("#")
        dest = posixpath.normpath(posixpath.join(posixpath.dirname(path), name)) if name else path
        if not (ROOT / dest).resolve().is_relative_to(ROOT) or not (ROOT / dest).exists():
            raise ValueError(f"{path} missing target {link}")
        if fragment and dest.endswith(".md") and fragment not in headings(dest):
            raise ValueError(f"{path} missing heading {link}")
        yield dest


def main():
    pages = [*ROOT.glob("*.md"), *(ROOT / "docs").rglob("*.md")]
    targets = {p.relative_to(ROOT).as_posix(): list(links(p.relative_to(ROOT).as_posix())) for p in pages}
    left, right = GUIDES
    diff = {s for s in set(targets[left]) ^ set(targets[right]) if s.startswith("docs/")}
    if diff:
        raise ValueError(f"README documentation or image links differ: {sorted(diff)}")
    blocks = [re.findall(r"```powershell\n(.*?)```", read(path), re.DOTALL) for path in GUIDES]
    if not blocks[0] or blocks[0] != blocks[1]:
        raise ValueError("Keep both sets of PowerShell examples in sync")
    script = re.search(r"\$Preview\s*=\s*(\d+)", read("build-windows-preview.ps1"))
    workflow = re.search(r"default: '(\d+)'", read(".github/workflows/windows-preview.yml"))
    if not script or not workflow or script[1] != workflow[1]:
        raise ValueError("Different preview defaults in the Windows script and workflow")
    print(f"{len(pages)} documents, {sum(map(len, targets.values()))} local links, "
          f"{len(blocks[0])} matching examples and preview {script[1]} checked")


if __name__ == "__main__":
    main()
