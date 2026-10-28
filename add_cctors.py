#!/usr/bin/env python3
# Inserts a V1 self-registration static cctor into each legacy element record
# that currently lacks one. Idempotent: skips if already present.
import re, io

ROOT = r"D:/fluentapps/repos/test/ReactorForUWP/Reactor.uwp"

# (element, control_fqn, bridge_handler, file)
ITEMS = [
    ("BitmapIconElement",            "Windows.UI.Xaml.Controls.BitmapIcon",            "BitmapIconV1Handler",            "Core/Element.ForkExtras.cs"),
    ("ImageIconElement",             "Microsoft.UI.Xaml.Controls.ImageIcon",           "ImageIconV1Handler",             "Core/Element.ForkExtras.cs"),
    ("RatingElement",                "Microsoft.UI.Xaml.Controls.RatingControl",        "RatingV1Handler",                "Core/Element.ForkExtras.cs"),
    ("TwoPaneViewElement",           "Microsoft.UI.Xaml.Controls.TwoPaneView",         "TwoPaneViewV1Handler",           "Core/Element.ForkExtras.cs"),
    ("VariableSizedWrapGridElement", "Windows.UI.Xaml.Controls.VariableSizedWrapGrid", "VariableSizedWrapGridV1Handler", "Core/Element.ForkExtras.cs"),
    ("NativeElement",                "Windows.UI.Xaml.Controls.Border",                "NativeV1Handler",                "Core/Element.ForkExtras.cs"),
    ("EmptyElement",                 "Windows.UI.Xaml.Controls.Grid",                  "EmptyV1Handler",                 "Core/Element.cs"),
    ("GroupElement",                 "Windows.UI.Xaml.Controls.Grid",                  "GroupV1Handler",                 "Core/Element.cs"),
]

def cctor(elem, ctrl, handler):
    return (
        "    static " + elem + "()\n"
        "    {\n"
        "        _ = global::Microsoft.UI.Reactor.Core.V1Protocol.Reg<\n"
        "            global::Microsoft.UI.Reactor.Core." + elem + ", " + ctrl + ", Reactor.Uwp.Internal." + handler + ">.Done;\n"
        "    }\n"
    )

for elem, ctrl, handler, rel in ITEMS:
    path = ROOT + "/" + rel
    with open(path, encoding="utf-8") as f:
        src = f.read()
    if ("Reg<global::Microsoft.UI.Reactor.Core." + elem) in src:
        print("SKIP (already has cctor):", elem)
        continue
    # Try body-open form: record ... up to first '{'
    m = re.search(r'public (?:sealed )?record ' + re.escape(elem) + r'\b(?:\s*\([^)]*\))?[^;{]*\{', src, re.DOTALL)
    if m:
        insert_at = m.end() - 1  # position of '{'
        src = src[:insert_at] + "{\n" + cctor(elem, ctrl, handler) + src[insert_at+1:]
        with open(path, "w", encoding="utf-8") as f:
            f.write(src)
        print("ADDED cctor (body):", elem)
        continue
    # One-liner form: record ... ;
    m2 = re.search(r'public (?:sealed )?record ' + re.escape(elem) + r'\b.*?;', src, re.DOTALL)
    if m2:
        # replace trailing ';' with ' {\n cctor }'
        end = m2.end() - 1  # position of ';'
        src = src[:end] + " {\n" + cctor(elem, ctrl, handler) + "}\n" + src[m2.end():]
        with open(path, "w", encoding="utf-8") as f:
            f.write(src)
        print("ADDED cctor (one-liner->body):", elem)
        continue
    print("NOT FOUND:", elem)
