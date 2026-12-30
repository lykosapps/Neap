---
name: test-build
description: Prepare and ship a four-number Neap test build (pre-release) for community headset owners. Use when someone says "test build", "ship 0.x.y.z", "prepare a test build", or wants to tag a pre-release after updating headset trackers.
---

# Test build

Four-number tags such as `v0.6.1.5` trigger `.github/workflows/release.yml` and
publish a pre-release with `CHANGELOG.md`'s **Unreleased** section as its notes.
Never push or tag until the owner gives one go-ahead for shipping.

## 1. Prepare locally

1. Finish code, tracker, and plain-language `CHANGELOG.md` (`## Unreleased`) edits,
   and run `bash tools/check.sh` (or `tools\check.ps1` on Windows) until green.
2. Update `README.md` and the affected `docs/headsets/*.md` trackers in one step:

   ```bash
   python3 tools/ship-test-build.py --prepare X.Y.Z.N --headsets stealth-600-gen-3,stealth-700-gen-3
   ```

   This updates each tracker's `Latest test build:` line and matching `README.md`
   row, then runs `python3 tools/release-check.py --test-build X.Y.Z.N --allow-dirty`.
3. Fix any `todo` items or plain-language warnings, then commit locally as
   `lykosapps <224482331+lykosapps@users.noreply.github.com>` in UTC with no
   `Co-Authored-By` trailer.

## 2. Draft any owner reply and ask once

If an owner issue needs a reply once the build is published, draft the plain-language
comment in the conversation scratch folder (no hex keys, USB IDs, or protocol jargon).
Ask the owner once to approve pushing `main`, tagging `vX.Y.Z.N`, watching the
Release workflow, and posting the comment.

## 3. Ship after approval

Carry through end to end in one command:

```bash
python3 tools/ship-test-build.py --ship X.Y.Z.N --issue N --comment-file /path/to/comment.md
```

Omit `--issue` and `--comment-file` when no issue comment is needed. The script:

1. Runs `python3 tools/release-check.py --test-build X.Y.Z.N` strictly.
2. Runs `git push origin main && git tag vX.Y.Z.N && git push origin vX.Y.Z.N`.
3. Polls GitHub Actions for the `Release` workflow on `vX.Y.Z.N` and watches it until it finishes.
4. Posts the issue comment only after the release build succeeds.
