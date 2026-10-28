#!/usr/bin/env python3
# Scans Reactor.uwp for the gap between legacy (old IElementHandler) element
# registrations and the V1 ControlRegistry-registered elements.
import re, glob, os

ROOT = r"D:/fluentapps/repos/test/ReactorForUWP/Reactor.uwp"
OBJ = os.path.join(ROOT, "obj")

OLD_HANDLER = re.compile(
    r'class\s+(\w*Handler)\b[^:{}]*?:\s*(?:global::)?(?:[\w.]+\.)?ElementHandler<([\w.]+),\s*([\w.]+)>'
)
V1_HANDLER = re.compile(r':\s*(?:global::)?(?:[\w.]+\.)?IElementHandler<([\w.:]+),\s*([\w.:]+)>')
REG = re.compile(r'Reg(?:Decorator|BaseDecorator)?<([\w.:]+),')
RUN_CC = re.compile(r'RunClassConstructor\(typeof\(([\w.:]+)\)\.TypeHandle\)')

def read(p):
    try:
        return open(p, encoding='utf-8', errors='ignore').read()
    except Exception:
        return ""

def simple(name):
    name = name.replace("global::", "")
    return name.split('.')[-1]

old = {}        # simple elem -> list of (ctrl, handler, file)
v1 = set()      # simple element names registered via V1

for p in glob.glob(os.path.join(ROOT, "**", "*.cs"), recursive=True):
    if p.replace("\\", "/").count("/obj/") or p.endswith(".g.cs"):
        continue
    t = read(p)
    for m in OLD_HANDLER.finditer(t):
        h, elem, ctrl = m.group(1), m.group(2), m.group(3)
        if "<" in elem or elem in ("TElement", "T", "TBase"):
            continue
        old.setdefault(simple(elem), []).append((ctrl, h, os.path.relpath(p, ROOT)))
    for m in V1_HANDLER.finditer(t):
        v1.add(simple(m.group(1)))
    for m in REG.finditer(t):
        v1.add(simple(m.group(1)))

for p in glob.glob(os.path.join(ROOT, "Hosting", "ReactorApp.BuiltIns.cs")):
    for m in RUN_CC.finditer(read(p)):
        v1.add(simple(m.group(1)))
    for m in REG.finditer(read(p)):
        v1.add(simple(m.group(1)))

obj_hits = 0
for p in glob.glob(os.path.join(OBJ, "**", "*.cs"), recursive=True):
    for m in REG.finditer(read(p)):
        obj_hits += 1
        v1.add(simple(m.group(1)))

gap = {}
for elem, lst in old.items():
    if elem in v1:
        continue
    seen = {}
    for ctrl, h, f in lst:
        seen.setdefault((ctrl, h), f)
    gap[elem] = list(seen.items())

print(f"old-handler elements : {len(old)}")
print(f"V1-registered set    : {len(v1)}   (obj Reg<> hits={obj_hits})")
print(f"GAP (old but no V1)  : {len(gap)}")
print("=" * 82)
for elem in sorted(gap):
    for (ctrl, h), f in gap[elem]:
        print(f"{elem:34} ctrl={ctrl:36} handler={h}")
print("=" * 82)
print("GAP_COUNT", len(gap))
