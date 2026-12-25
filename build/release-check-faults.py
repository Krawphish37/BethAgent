"""Puts faults BethAgent once had back into a COPY of its tree, one for each part of the release check, to see that the check
still catches every one of them. After a change to the check itself (what runs beside what, what is shared, what is left out):

    git worktree add --detach <copy> && python -I build/release-check-faults.py <copy>
    git -C <copy> commit -qam "NOT FOR USE: faults put back in"
    bash <copy>/build/release-check.sh <a new work folder>      (must end with RESULT: FAIL, each part below among the FAIL lines)

A commit, because the check builds what is committed. Never do this in the tree you work in: it refuses one that is on a branch.
A line that isn't found any more is an error: look where that code went and mend the line here.
First done 2026-12-24 (GAPS S308): all seven were caught."""
import os, subprocess, sys

FAULTS = [
    ('the column check', 'S242: angles read in radians', 'BethAgent.SchemaGen/LoquiXml.cs',
     'if (e.Attribute("isRotation")?.Value == "true" && row.Multiplier == null)', 'if (e.Attribute("isRotation")?.Value == "FAULT" && row.Multiplier == null)'),
    ('the walk check', 'S252: script references read as one struct', 'BethAgent.SchemaGen/LoquiXml.cs',
     'if (o.Struct && o.Abstract && model.Ancestry(o.Name)', 'if (o.Name == "FAULT" && o.Struct && o.Abstract && model.Ancestry(o.Name)'),
    ('the refs check', "S270: a FormID written in digits in an activity's text", 'BethAgent.Index/ByteSearch.cs',
     'bool text = data[pos..].StartsWith("ATAV"u8);', 'bool text = data[pos..].StartsWith("FAUL"u8);'),
    ('the made statements', 'S283: two records of different types under one FormKey', 'BethAgent.Query/Session.Narrow.cs',
     '_sharing.TryGetValue(signature, out var others)', '_sharing.TryGetValue("FAULT" + signature, out var others)'),
    ('the two-way questions', "S275: the bytes of a record whose plugin's master isn't installed", 'BethAgent.Pack/Engine/RecordTool.cs',
     'if (view == "raw" && RawWithoutMasters.Run(', 'if (view == "FAULT" && RawWithoutMasters.Run('),
    ('the questions about made plugins', "S283: Starfield's death item goes with another flag", 'BethAgent.Reports/ActorPlaces.cs',
     'p == ActorPart.DeathItem && !GameInfo.IsStarfield ?', 'p == ActorPart.DeathItem ?'),
    ('the questions to the service (made-answers-serve)', "the agent server's hint for a wrong argument", 'BethAgent.Mcp/ToolCheck.cs',
     '(plain is "what" or "type") ? "kind"', '(plain is "what" or "FAULT") ? "kind"'),
]

if len(sys.argv) != 2: print(__doc__); sys.exit(2)
root = os.path.abspath(sys.argv[1])
if subprocess.run(['git', '-C', root, 'symbolic-ref', '-q', 'HEAD'], capture_output=True).returncode == 0:
    print(f'{root} is on a branch: give a detached copy (git worktree add --detach <copy>)'); sys.exit(2)
texts, wrong = {}, 0
for part, what, name, old, new in FAULTS:
    path = os.path.join(root, *name.split('/'))
    text = texts.get(path) or open(path, encoding='utf-8', newline='').read()
    if text.count(old) != 1: print(f'NOT FOUND  {what}: {name} holds that line {text.count(old)} times'); wrong += 1
    texts[path] = text.replace(old, new); print(f'{part} must fail: {what} ({name})')
if wrong: print('Nothing was changed.'); sys.exit(1)
for path, text in texts.items(): open(path, 'w', encoding='utf-8', newline='').write(text)
