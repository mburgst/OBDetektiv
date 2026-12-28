#!/usr/bin/env python3
"""Dependency-free source structure verification; not a C# or Avalonia build."""
from pathlib import Path
import json
import re
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]


def is_source(path):
    # A worktree may itself live under another checkout's artifacts directory.
    return {'bin', 'obj', 'artifacts'}.isdisjoint(path.relative_to(root).parts)


props = ET.parse(root / 'Directory.Build.props').getroot()
version = props.findtext('.//Version')
assert version and re.fullmatch(r'\d+\.\d+\.\d+', version), 'Invalid project version'
xmls = sorted(p for p in root.rglob('*') if p.suffix in {'.axaml', '.csproj', '.slnx', '.props'} and is_source(p))
assert root / 'OBDetektiv.slnx' in xmls, 'Solution missing from source scan'
refs = 0
for p in xmls:
    tree = ET.parse(p)
    for node in tree.findall('.//ProjectReference'):
        refs += 1
        assert (p.parent / node.attrib['Include']).is_file(), f'Missing reference in {p}'
    if p.suffix == '.slnx':
        for node in tree.findall('.//Project'):
            assert (p.parent / node.attrib['Path']).is_file(), 'Missing solution project'
ui = root / 'src/OBDetektiv.Desktop'
window = (ui / 'MainWindow.axaml').read_text(encoding='utf-8')
code = '\n'.join(p.read_text(encoding='utf-8') for p in ui.glob('*.cs'))
commands = sorted(set(re.findall(r'Command="\{Binding (\w+)', window)))
for cmd in commands:
    assert re.search(r'\bICommand\s+' + re.escape(cmd) + r'\s*\{', code), f'Missing command property {cmd}'
handlers = sorted(set(re.findall(r'\bClick="(\w+)"', window)))
for handler in handlers:
    assert re.search(r'\b' + re.escape(handler) + r'\s*\(', code), f'Missing handler {handler}'
pages = len(re.findall(r'<TabItem\s', window))
assert re.search(r'PageCount\s*=\s*'+str(pages)+r'\s*;', code), 'Page count mismatch'
for target in re.findall(r'CommandParameter="(\d+)"', window):
    assert int(target) < pages, f'Invalid navigation target {target}'
# Catch duplicate column-zero named declarations in file-scoped namespaces.
# Deliberately lightweight; does not parse C# or replace Roslyn.
declarations = {}
for p in (root / 'src').rglob('*.cs'):
    if not is_source(p):
        continue
    source = p.read_text(encoding='utf-8-sig')
    ns = re.search(r'^namespace ([\w.]+);', source, re.M)
    if not ns:
        continue
    for modifiers, name in re.findall(r'^((?:(?:public|internal|sealed|static|abstract|partial|readonly) +)*)(?:class|struct|interface|enum|record(?: +struct| +class)?) +(\w+)\b', source, re.M):
        key = (ns.group(1), name)
        partial = 'partial' in modifiers.split()
        if key in declarations:
            previous, was_partial = declarations[key]
            assert partial and was_partial, f'Duplicate type {key}: {previous} and {p}'
        declarations[key] = (p, partial)
assert declarations, 'No C# types found in source scan'
examples = sorted((root / 'examples').glob('*.json'))
for p in examples:
    json.loads(p.read_text(encoding='utf-8-sig'))
for name in ['prepare-hardware.ps1', 'package-windows.ps1']:
    assert 'Directory.Build.props' in (root / name).read_text(encoding='utf-8'), f'Version not read centrally: {name}'
assert 'version=AppVersion.Value' in (root/'src/OBDetektiv.Cli/Program.cs').read_text(encoding='utf-8')
assert 'MIT License' in (root/'LICENSE').read_text(encoding='utf-8')
print(json.dumps(dict(version=version,xml_files=len(xmls),project_references=refs,pages=pages,command_properties=len(commands),click_handlers=len(handlers),json_examples=len(examples),named_types=len(declarations),result='static checks passed',limitation='not a C# build or UI runtime validation'),indent=2))
