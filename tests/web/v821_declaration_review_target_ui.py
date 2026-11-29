"""A real declaration Review uses the sole target declared by its project."""

import sys

from playwright.sync_api import expect, sync_playwright

import v666_workspace_finder_fixture as fixture
from v821_project_browser_search_labels import NS, browser_window


def exercise(page, manifest, multiple):
    browser = browser_window(page)
    for kind, label, name in (
        ("concept", "개념 선언 생성", "TargetConcept"),
        ("module", "모듈 생성", "TargetModule"),
    ):
        before = manifest.read_bytes()
        browser.locator("[data-new]").click()
        page.locator(".context-menu").get_by_role("button", name=label, exact=True).click()
        page.locator("#new-declaration-name").fill(name)
        page.locator("#new-declaration").click()
        window = page.locator('.window[data-key="declaration"]')
        expect(window.locator("[data-declaration-id]")).to_have_text(f"{NS}::{name}")
        source = manifest.parent / "elements" / f"{name}.celem"
        assert manifest.read_bytes() == before and not source.exists()
        if kind == "module":
            window.locator("[data-decl-property=description]").fill("A module description")
            window.locator('[data-declaration-header-action="save"]').click()
            expect(page.locator("#project-menu")).to_be_enabled()
            assert fixture.state()["declaration"]["description"] == "A module description"
            assert manifest.read_bytes() == before and not source.exists()

        mark = len(fixture.requests)
        start_review = window.locator("[data-declaration-review]")
        start_review.click()
        if multiple and kind == "concept":
            targets = page.locator('.window[data-key="targets"]')
            expect(targets).to_be_visible()
            assert not any(row["endpoint"] == "reviewGroup" for row in fixture.requests[mark:])
            targets.locator("[data-target-choice]").select_option("portable")
            targets.locator("[data-close]").click()
            start_review.click()
        page.locator("#review-creation").click()
        review = page.locator('.window[data-key="review"]')
        expect(review.locator("#confirm")).to_be_enabled()
        requests = [row for row in fixture.requests[mark:] if row["endpoint"] == "reviewGroup"]
        assert requests and all(row["input"]["target"] == "portable" for row in requests)
        assert set(fixture.state()["review"]["requiredIds"]) == {f"{NS}::{name}", f"{NS}::ProjectManifest"}
        assert manifest.read_bytes() == before and not source.exists()
        review.locator("#confirm").click()
        expect(review).not_to_be_visible(timeout=60000)
        assert source.read_text().startswith(f"{kind} {NS}::{name}")
        assert f"element {name} {kind}" in manifest.read_text()
        window.locator("[data-close]").click()
        source_close = page.locator('.window[data-key="source"]:visible [data-close]')
        if source_close.count():
            source_close.first.click()


if __name__ == "__main__":
    manifest = fixture.projects[0]
    multiple = "--multiple" in sys.argv
    text = manifest.read_text().replace("target linux Confectory.Build.DotNet::Linux;", "")
    if not multiple:
        text = text.replace("target windows Confectory.Build.DotNet::Portable;", "")
    if "--large" in sys.argv:
        rows = []
        for index in range(400):
            name = f"ReviewTargetObject{index:03}"
            (manifest.parent / f"{name}.celem").write_text(f"object {NS}::{name} {{}}\n")
            rows.append(f'element {name} object "{name}.celem";\n')
        text = text.rstrip()[:-1] + "".join(rows) + "}\n"
    manifest.write_text(text)
    fixture.start(0)
    try:
        with sync_playwright() as playwright, playwright.chromium.launch(
                executable_path="/usr/bin/chromium", args=["--no-sandbox"]) as browser:
            expect.set_options(timeout=30000)
            page = fixture.setup(browser)
            page.set_viewport_size({"width": 1500, "height": 950})
            exercise(page, manifest, multiple)
            assert not fixture.errors and not fixture.external, (fixture.errors, fixture.external)
            fixture.checked("Concept and module Review use the declared portable target")
    finally:
        fixture.stop()
