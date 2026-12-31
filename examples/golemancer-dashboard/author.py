import json
"""Proposals for an empty workshop. Supply a fresh workspace_list after each approval.
No connection secret, approval or execution is held by this module.
"""
PACK = "Golemancer.Craft::Assemble"
PROJECT = "Golemancer.Dashboard::"
ROOT = PROJECT + "Widget__Mill"
BUILT = PROJECT + "Widget__State___Units"
MADE = PROJECT + "Widget__State___Ok"


def proposal(data):
    """Return (tool name, arguments without scopeId or projectId), or None."""
    revision = data["revision"]
    widget = data.get("widget")
    if not widget:
        spec = data["blankPanel"]
        if spec["entry"] != PROJECT + "Entry" or 1 not in spec["widgetButtonCounts"]:
            raise ValueError("Expected the unmodified workshop entry")
        return spec["editableDocument"], dict(
            revision=revision, entry=spec["entry"], screen="Mill", state="Wood",
            type="int", initial=0, buttons=[dict(
                id="Gather", label="목재 채집", key="Enter", function="Harvest",
                input="wood", expression="step > 0 && wood <= 2147483647 - step ? wood + step : wood",
                literals=[dict(name="step", literal=2)])])
    if widget["root"] != ROOT:
        raise ValueError("Different document")
    states = {row["id"]: row for row in widget["states"]}
    for key, name, label, t, value in [(BUILT, "Units", "골렘", "int", 0),
                                       (MADE, "Ok", "성공", "bool", False)]:
        if key not in states:
            create = widget["createState"]
            return create["tool"], dict(revision=revision, root=create["root"],
                                         id=name, label=label, type=t, initial=value)
        if states[key]["type"] != t or not states[key]["independent"]:
            raise ValueError("Wrong state type or ownership")

    fn = next(f for f in widget["outputFunctions"] if f["id"] == PACK)
    def pins(k):
        return [(p["name"], p["type"]) for p in fn[k]]
    if (fn["origin"] != "pack" or fn["packVersion"] != "1" or fn["result"] != "int"
            or pins("inputs") != [("wood", "int"), ("built", "int")]
            or pins("outputs") != [("remaining", "int"), ("made", "bool")]):
        raise ValueError("Check the approved pack and available control slots")
    binding = {"$ref": fn["id"], "signature": fn["signature"], "packVersion": fn["packVersion"],
               "arguments": [dict(name="wood", source=ROOT), dict(name="built", source=BUILT)],
               "result": BUILT, "outputs": [dict(name="remaining", state=ROOT), dict(name="made", state=MADE)]}
    pages = {s["id"]: s for s in widget["screens"]}
    controls = {c["id"]: c for c in widget["controls"]}
    craft = PROJECT + "Widget__Load"
    depot = PROJECT + "Widget__Delivered"

    def call(name, sources, target, **extra):
        f = next(f for f in widget["functions"] + widget["outputFunctions"]
                 if f["id"] == "Golemancer.Transport::" + name)
        if (f["origin"] != "pack" or f["packVersion"] != "1" or f["result"] != "int"
                or [(a["name"], a["type"]) for a in f["inputs"]] != [(k, "int") for k in sources]
                or [(a["name"], a["type"]) for a in f.get("outputs", [])] !=
                [(a["name"], "int") for a in extra.get("outputs", [])]):
            raise ValueError("Unexpected logistics contract")
        return {"$ref": f["id"], "signature": f["signature"], "packVersion": f["packVersion"],
                "arguments": [dict(name=k, source=v) for k, v in sources.items()], "result": target, **extra}

    def visit(dest, key, label):
        return dict(id="Visit", key=key, label=label, binding={"$ref":dest,"navigate":True})

    def screen(name, title, initial, buttons):
        spec = widget["addScreen"]
        if len(buttons) not in spec["buttonCounts"] or any(x["key"] not in spec["keys"] for x in buttons):
            raise ValueError("Screen unavailable")
        return spec["tool"], dict(revision=revision, root=ROOT, id=name, title=title, initial=initial, buttons=buttons)

    def add(page, y, control):
        spec = pages[page]["addButton"]
        if not spec or y not in spec["freeY"] or control["key"] not in spec["keys"]:
            raise ValueError("Control slot unavailable")
        return spec["tool"], dict(revision=revision, screen=page, y=y, **control)

    build = dict(id="Build", label="골렘 조립 (목재 3)", key="Space", binding=binding)
    if ROOT+"__Build" not in controls:
        return add(ROOT, 200, build)
    if craft not in pages:
        return screen("Load", "제작", 1, [build, visit(ROOT, "KeyB", "채집으로")])
    if depot not in pages:
        return screen("Delivered", "운반", 0, [visit(craft, "KeyB", "제작으로")])
    if depot+"__Carry" not in controls:
        return add(depot, 200, dict(id="Carry", key="Enter", label="골렘 운반",
            binding=call("Carry", {"built": BUILT, "size": craft, "delivered": depot},
                         depot, outputs=[dict(name="remaining", state=BUILT)])))
    if craft+"__Depot" not in controls:
        return add(craft, 64, dict(visit(depot, "KeyA", "운반으로"), id="Depot"))
    if ROOT+"__Visit" not in controls:
        return add(ROOT, 64, visit(craft, "KeyA", "제작으로"))
    label = PROJECT+"Widget__State___Label"
    if label not in states:
        s = widget["createState"]
        return s["tool"],dict(revision=revision,root=s["root"],id="Label",label="이름",type="string",initial="공방")
    # Install the three readouts together only if the screens are untouched.
    if all(pages[k]["displayVersion"]==0 for k in [ROOT,craft,depot]):
        def row(name, source, x, fmt):
            return dict(id=name,state=source,type=states[source]["type"],x=x,y=14,width=112,format=fmt)
        labels = [row("Name",label,8,"{value}"),row("Wood",ROOT,124,"목재 {value}"),
                  row("Count",BUILT,240,"골렘 {value}"),row("Ok",MADE,356,"완료 {value}")]
        return "workspace_stage",dict(revision=revision,changes=[
            dict(id=k,field="StatusLabels",version=0,value=json.dumps(labels,ensure_ascii=False)) for k in (ROOT,craft,depot)])
    return None
