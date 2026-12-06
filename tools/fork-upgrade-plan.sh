#!/usr/bin/env bash
# Lists the commits of this fork's release branch and tells for each one whether it has to be carried over to a
# new upstream release, or whether the new release already contains it. See docs/Fork.md.
#
# Usage: tools/fork-upgrade-plan.sh <new-base> [old-base] [branch]
#   new-base  the upstream release to move to, e.g. v0.12.0
#   old-base  the upstream release the branch is based on (default: the newest v* tag without -cf in the branch)
#   branch    the fork's release branch (default: HEAD)
#
# Verdicts:
#   DROP  the new base contains it: a cherry-picked upstream commit, a merged upstream PR of ours, an identical
#         patch, or a known equivalent from docs/fork-equivalents.cfg
#   KEEP  fork-only, or not upstream yet: carry it over with git cherry-pick
#   CHECK the patch is already in the code of the new base, or the upstream state is unknown: decide by hand
set -euo pipefail

new_base=${1:?usage: $0 <new-base> [old-base] [branch]}
branch=${3:-HEAD}
old_base=${2:-$(git describe --tags --abbrev=0 --match 'v*' --exclude '*-cf.*' "$branch")}
upstream_repo=MUnique/OpenMU
root=$(git rev-parse --show-toplevel)
equivalents="$root/docs/fork-equivalents.cfg"

git rev-parse --verify --quiet "$new_base^{commit}" >/dev/null || { echo "Unknown revision '$new_base'. Fetch the upstream tags first: git fetch upstream --tags" >&2; exit 1; }

is_in_new_base() { git merge-base --is-ancestor "$1" "$new_base" 2>/dev/null; }

# The index of the new base, to check whether a patch is already in its code without a worktree.
index=$(mktemp)
trap 'rm -f "$index"' EXIT
GIT_INDEX_FILE=$index git read-tree "$new_base"

# Commits with an identical patch in the new base are marked with '-' by git cherry.
identical=$(git cherry "$new_base" "$branch" "$old_base" | sed -n 's/^- //p')

echo "Plan to move $branch from $old_base to $new_base"
echo
keep=()
for commit in $(git rev-list --reverse --no-merges "$old_base..$branch"); do
    short=$(git rev-parse --short "$commit")
    subject=$(git log -1 --format=%s "$commit")
    message=$(git log -1 --format=%B "$commit")
    verdict=""
    reason=""

    picked=$(sed -n 's/^(cherry picked from commit \([0-9a-f]*\))$/\1/p' <<<"$message" | head -1)
    pr=$(git log -1 --format='%(trailers:key=Upstream-PR,valueonly)' "$commit" | sed -n 's/.*#\([0-9]*\).*/\1/p' | head -1)
    equivalent=$(git log -1 --format='%(trailers:key=Upstream-Equivalent,valueonly)' "$commit" | head -1)
    if [ -z "$equivalent" ] && [ -f "$equivalents" ]; then
        equivalent=$(awk -v c="$commit" '$1 !~ /^#/ && NF >= 2 && index(c, $1) == 1 { print $2; exit }' "$equivalents")
    fi

    # An entry of docs/fork-equivalents.cfg can name the upstream pull request instead: #<number>.
    if [[ "$equivalent" =~ ^#([0-9]+)$ ]]; then
        pr=${pr:-${BASH_REMATCH[1]}}
        equivalent=""
    fi

    if [ -n "$picked" ]; then
        if is_in_new_base "$picked"; then verdict=DROP; reason="upstream ${picked:0:9}"; else verdict=KEEP; reason="upstream ${picked:0:9} is not in $new_base"; fi
    elif grep -qx "$commit" <<<"$identical"; then
        verdict=DROP; reason="identical patch upstream"
    elif [ -n "$equivalent" ]; then
        if is_in_new_base "$equivalent"; then verdict=DROP; reason="equivalent upstream ${equivalent:0:9}"; else verdict=KEEP; reason="equivalent ${equivalent:0:9} is not in $new_base"; fi
    elif [ -n "$pr" ]; then
        merge=$(gh pr view "$pr" -R "$upstream_repo" --json mergeCommit -q '.mergeCommit.oid // ""' 2>/dev/null || echo "?")
        if [ "$merge" = "?" ]; then verdict=CHECK; reason="PR #$pr: state unknown (gh failed)"
        elif [ -z "$merge" ]; then verdict=KEEP; reason="PR #$pr not merged"
        elif is_in_new_base "$merge"; then verdict=DROP; reason="PR #$pr merged"
        else verdict=KEEP; reason="PR #$pr merged after $new_base"; fi
    elif git show "$commit" | GIT_INDEX_FILE=$index git apply --cached --check -R - 2>/dev/null; then
        verdict=CHECK; reason="the change is already in the code of $new_base"
    else
        verdict=KEEP; reason="fork-only"
    fi

    printf '%-5s %s %-70.70s  %s\n' "$verdict" "$short" "$subject" "$reason"
    [ "$verdict" = KEEP ] && keep+=("$short")
done

echo
if [ ${#keep[@]} -gt 0 ]; then
    echo "Carry over (after checking the CHECK lines):"
    echo "  git switch -c release/${new_base#v} $new_base   # adjust the branch name to the release line"
    echo "  git cherry-pick ${keep[*]}   # without -x: an upstream origin stays the first cherry-picked line"
else
    echo "Nothing to carry over."
fi
