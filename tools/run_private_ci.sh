#!/usr/bin/env bash
# Run a CI command without forwarding its output or changing its exit status.
set +x
set -eu
umask 077

stage=${1-}
case "$stage" in
  python-tests|restore|build|browser-install|web|api|known-defect) ;;
  *) printf '%s\n' 'CI_PRIVATE_STAGE_INVALID' >&2; exit 2 ;;
esac
shift
if [[ "${1-}" != "--" || $# -lt 2 ]]; then
  printf '%s\n' 'CI_PRIVATE_COMMAND_INVALID' >&2
  exit 2
fi
shift
private_dir="${RUNNER_TEMP:?}/qa-private"
mkdir -p "$private_dir"
status=0
"$@" > "$private_dir/$stage.log" 2>&1 || status=$?
printf '%s\n' "$status" > "$private_dir/$stage.exit"
printf '%s: exit %d\n' "$stage" "$status"
exit "$status"
