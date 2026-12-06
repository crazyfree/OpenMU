# This fork

This fork runs a server on an upstream release of [MUnique/OpenMU](https://github.com/MUnique/OpenMU) plus a
few commits of its own. This page describes how these commits are kept apart from upstream, so the fork can move
to the next upstream release without carrying over what upstream already has.

## Branches and tags

* `release/<major.minor>`, e.g. `release/0.11`: the upstream release tag (`v0.11.0`) plus the commits of this
  fork. It is never merged with upstream `master`.
* `v<upstream version>-cf.<n>`, e.g. `v0.11.0-cf.8`: a release of this fork. Pushing such a tag builds the server
  image (see [fork-image.yml](../.github/workflows/fork-image.yml)). The annotated tag lists all changes since
  the previous `-cf` tag.
* `fix/...` branches from upstream `master`: a fix of this fork sent upstream as a pull request.

## Every commit says where it comes from

| Kind | Marker | When moving to a new upstream release |
|---|---|---|
| Upstream commit taken early | `git cherry-pick -x <sha>`, which adds `(cherry picked from commit <sha>)` | dropped if the release contains `<sha>` |
| Our fix, sent upstream as a pull request | trailer `Upstream-PR: MUnique/OpenMU#<n>` | dropped if the pull request is merged into the release |
| Our change which upstream solved in its own way | trailer `Upstream-Equivalent: <sha>` | dropped if the release contains `<sha>` |
| Fork only (languages, deployment, image build, own features) | none | carried over |

Rules:

* Take upstream commits only with `git cherry-pick -x`, also when the conflicts have to be resolved by hand.
* A fix which isn't specific to this server goes upstream, too: commit it on the release branch, cherry-pick it
  onto a `fix/...` branch from upstream `master`, open the pull request and add its number to the commit on the
  release branch before pushing: `git commit --amend --no-edit --trailer "Upstream-PR: MUnique/OpenMU#<n>"`.
* A commit which is already pushed can't get a trailer anymore. Its upstream equivalent, or the number of its
  pull request (`#<n>`), goes into [fork-equivalents.cfg](fork-equivalents.cfg) instead.

## Moving to a new upstream release

1. `git fetch upstream --tags`
2. `tools/fork-upgrade-plan.sh v0.12.0` lists every commit of the release branch since its upstream release as
   `DROP` (the new release has it), `KEEP` (to carry over) or `CHECK` (the change is already in the new code, or
   the state of its pull request is unknown: decide by hand).
3. Create the new release branch from the release tag and carry the `KEEP` commits over with the command the
   script prints: `git switch -c release/0.12 v0.12.0` and `git cherry-pick ...`, without `-x`: the message of a
   commit taken from upstream keeps its `(cherry picked from ...)` line anyway, while `-x` would add one which
   points to the old fork commit.
4. Empty [fork-equivalents.cfg](fork-equivalents.cfg) except for its header, build, run all tests, and tag
   `v0.12.0-cf.1`. The tag message lists the carried over commits and the dropped ones with their upstream
   counterpart.

A commit of ours and a different upstream commit which fix the same thing look unrelated to git. Unless they are
marked as equivalents, such a commit is listed as `KEEP` and causes a conflict or a duplicate when it is carried
over; this is the case the markers are there for.
