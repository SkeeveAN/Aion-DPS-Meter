#!/usr/bin/env bash
# All checks in one go: backend tests in 3 time zones, gear calc check, client build + selftest (console only, no window).
cd "$(dirname "$0")/.." || exit 1
DOTNET="/mnt/c/Program Files/dotnet/dotnet.exe"
fail=0
step() { echo "== $1"; shift; "$@" >/tmp/run-all-tests.out 2>&1 && echo "   ok" || { echo "   FAILED"; tail -25 /tmp/run-all-tests.out; fail=1; }; }

for tz in UTC America/Los_Angeles Asia/Seoul; do
  step "backend tests ($tz)" bash -c "cd Backend && TZ=$tz node --import tsx --test 'src/**/*.test.ts'"
done
step "gear calc check" python3 -I Tools/aion2-dat/test_gear_calc.py
step "client build" "$DOTNET" build Client/AionDPS.csproj -c Release
step "client selftest" bash -c "cd Client/bin/Release/net10.0-windows10.0.19041.0 && '$DOTNET' 'Aion DPS.dll' selftest"
exit $fail
