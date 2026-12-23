#!/usr/bin/env bash
# Fails when the tree contains data that must not be public: a real station IP, MAC addresses, personal names,
# user paths, tokens. Run before every push; CI runs it too. Usage: tools/scrub-check.sh [directory]
set -uo pipefail
DIR="${1:-$(cd "$(dirname "$0")/.." && pwd)}"
cd "$DIR"
fail=0
check() { # description, extended regex
  local hits
  hits=$(grep -rIEn --exclude-dir=.git --exclude-dir=build --exclude-dir=bin --exclude-dir=obj --exclude-dir=plans --exclude=scrub-check.sh -e "$2" . 2>/dev/null || true)
  if [[ -n "$hits" ]]; then echo "SCRUB FAIL: $1"; echo "$hits" | cut -c1-160 | head -5; fail=1; fi
}
check "private names"            'Ruslan|Oleg|twiceon|Холодняк'
check "real station address"     '192\.168\.0\.22'
check "user home paths"          '/Users/[A-Za-z]'
check "e-mail addresses"         '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[a-z]{2,}'
check "tokens and private keys"  'gh[opsu]_[A-Za-z0-9]{20,}|BEGIN (RSA |EC )?PRIVATE KEY|AKIA[0-9A-Z]{16}'
# MAC addresses and 12 hex digit serials other than all zeros
hits=$(grep -rIEn --exclude-dir=.git --exclude-dir=build --exclude-dir=bin --exclude-dir=obj --exclude-dir=plans --exclude=scrub-check.sh --exclude=app.manifest -e '\b([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b|\b[0-9a-f]{12}\b' . 2>/dev/null | grep -vE '\b0{12}\b|[0-9a-f]{32}|[0-9a-f]{40}|[0-9a-f]{64}' || true)
if [[ -n "$hits" ]]; then echo "SCRUB FAIL: MAC address or device serial"; echo "$hits" | cut -c1-160 | head -5; fail=1; fi
[[ $fail -eq 0 ]] && echo "scrub check passed"
exit $fail
