"""Proposals for an empty workshop. Supply a fresh workspace_list after each approval.
No connection secret, approval or execution is held by this module.
"""
PACK = "Golemancer.Craft::Assemble"
PROJECT = "Golemancer.Workshop::"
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
    if any(c["id"] == ROOT + "__Build" for c in widget["controls"]):
        return None
    add = next(s["addButton"] for s in widget["screens"] if s["id"] == ROOT)
    fn = next(f for f in widget["outputFunctions"] if f["id"] == PACK)
    def pins(k):
        return [(p["name"], p["type"]) for p in fn[k]]
    if (fn["origin"] != "pack" or fn["packVersion"] != "1" or fn["result"] != "int"
            or pins("inputs") != [("wood", "int"), ("built", "int")]
            or pins("outputs") != [("remaining", "int"), ("made", "bool")]
            or "Space" not in add["keys"] or 200 not in add["freeY"]):
        raise ValueError("Check the approved pack and available control slots")
    binding = {"$ref": fn["id"], "signature": fn["signature"], "packVersion": fn["packVersion"],
               "arguments": [dict(name="wood", source=ROOT), dict(name="built", source=BUILT)],
               "result": BUILT, "outputs": [dict(name="remaining", state=ROOT), dict(name="made", state=MADE)]}
    return add["tool"], dict(revision=revision, screen=ROOT, id="Build",
                             label="골렘 조립 (목재 3)", key="Space", y=200, binding=binding)
