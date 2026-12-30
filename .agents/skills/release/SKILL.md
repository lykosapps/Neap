---
name: release
description: Get Neap ready to release and find what stands between main and a tag. Use when someone says "release", "ship it", "is it ready to tag", "cut a version" or names a version to release.
---

# Release

This skill gets `main` ready, reports what is left, and carries out the push
and tag once the owner approves. Never push, tag, publish or merge into `main`
without being asked for that step. For four-number test builds, use the
`test-build` skill.

## 1. Where it stands

- **Run the read-only check first** (in the main checkout, on `main`):

  ```
  python3 tools/release-check.py
  ```

  It changes nothing. Each line is `ok`, `todo` or `note`. A failed fetch means
  another GitHub account is signed in: check `gh auth status`.
- **Report the `todo` lines** in plain words, most important first.

## 2. Make it ready

- **Version and changelog:** run `python3 tools/prepare-release.py X.Y.Z`
  (use `--dry-run` first to preview) to bump `<Version>` in
  `Directory.Build.props` and roll `## Unreleased` into today's UTC heading in
  `CHANGELOG.md`. Commit both together. Use `--no-fetch` on `release-check.py`
  for fast offline re-checks.
- **Backlog:** the items `release-check.py` lists for before the tag are done,
  or the owner moves them.

## 3. The checks a release needs

Run them on the Release build, one at a time, as the `screen-checks` skill
says: on the hidden desktop, asking only for parts that need the screen. Say
the time before starting: together they take about half an hour.

- **Every screen check:** `-Run 'tools\ui\run.ps1 all -Inside'`. A release is
  the one time `all` is right; for a single change, size the checks instead.
- **Accessibility:** `-Run 'tools\ui\run.ps1 access -Inside'`.
- **The pretend walk:** `tools\pretend-quiet.ps1` with no `-Run`.
- **The headset:** the `headset-checks` skill, with the parts and numbered checks
  `CONTRIBUTING.md` lists under "Before a release".

A failed part is fixed and rerun alone, never the whole batch.

## 4. Approval and ship

- **Rerun `python3 tools/release-check.py`.** It should end with nothing to do.
- **Ask once for approval** to push `main`, tag `v<version>`, push the tag, and
  watch `.github/workflows/release.yml` build and publish the release.
- **Once approved, carry it through:**

  ```bash
  git push origin main && git tag v<version> && git push origin v<version>
  ```

  Then locate and watch the triggered `Release` workflow with `gh run list` and
  `gh run watch <id> --exit-status`.
- **Test builds** carry a fourth number (`0.6.1.5`) and are published as
  pre-releases using `tools/ship-test-build.py` (see the `test-build` skill).
- **Editing a published release** needs the project's GitHub account signed in
  (`gh auth status`, then `gh auth switch`); switch back afterwards.
