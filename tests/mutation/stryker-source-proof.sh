#!/usr/bin/env bash
# Disposable CI-only source proof. Never distribute the patched tool binary.
set -euo pipefail
root="${GITHUB_WORKSPACE:?}"
out="${RUNNER_TEMP:?}/stryker-proof"
src="$root/.ci-stryker-src"
native="$root/.ci-libgit2-src"
cli="$RUNNER_TEMP/stryker-cli"
mkdir -p "$out" "$RUNNER_TEMP/stryker-nuget" "$RUNNER_TEMP/arch-nuget" "$RUNNER_TEMP/stryker-home"
test "$(git -C "$src" rev-parse HEAD)" = dac2b187122a4043cacac752a062e4b14c4442dd
test "$(git -C "$src" rev-parse HEAD^{tree})" = d4f2fcbc384f376c9c164c44e34d2ecdcb943da8
test "$(git -C "$native" rev-parse HEAD)" = 12cc3b52ce711628af6ec133230e1d42db601c39
test "$(git -C "$native" rev-parse HEAD^{tree})" = 252fd5b60d926e98effd8c441a8d4ccb3dcb130d
test -z "$(git -C "$src" status --porcelain --untracked-files=no)"
test -z "$(git -C "$native" status --porcelain --untracked-files=no)"
printf '%s\n' "$(git -C "$src" rev-parse HEAD)" "$(git -C "$native" rev-parse HEAD)" > "$out/upstream-commits.txt"
dotnet --list-sdks | tee "$out/sdk.txt"
dotnet --list-runtimes | tee "$out/runtime.txt"
grep -q '^10.0.405 ' "$out/sdk.txt"
grep -q '^11.0.101 ' "$out/sdk.txt"
grep -q '^Microsoft.NETCore.App 10.0.16 ' "$out/runtime.txt"
grep -q '^Microsoft.NETCore.App 11.0.1 ' "$out/runtime.txt"

lock="$src/src/Stryker.CLI/Stryker.CLI/packages.lock.json"
bash tests/mutation/audit-stryker.sh lock "$lock" "$out"
bash tests/mutation/audit-stryker.sh assets tests/mutation/reporter-dependencies.json "$out"
cp "$lock" "$out/upstream-cli-lock.json"

# Restore the exact reporter asset via official npm archive, not an unverified CDN.
curl --fail --silent --show-error --retry 3 --max-time 120 \
  https://registry.npmjs.org/mutation-testing-elements/-/mutation-testing-elements-3.9.0.tgz -o "$RUNNER_TEMP/mte.tgz"
test "$(openssl dgst -sha512 -binary "$RUNNER_TEMP/mte.tgz" | openssl base64 -A)" = '3G4GhBO8Wc/ZrqOJ5uT8AbM1h/ew9kfX0MIlpy59gWu/amMZyKH3TreKAOMwwXNibhZMOL7A3n5nFvhYWLdtYQ=='
asset="$src/src/Stryker.Core/Stryker.Core/Reporters/Html/Files/dist/mutation-test-elements.js"
mkdir -p "$(dirname "$asset")"
tar -xOzf "$RUNNER_TEMP/mte.tgz" package/dist/mutation-test-elements.js > "$asset"
echo "751fb010242b0b44e32d84fe7fe0b9ff1da182823b94f59f5c52b001fcfc163b  $asset" | sha256sum --check
sha256sum "$asset" > "$out/reporter.sha256"

# Use the existing official .NET 10 SDK for upstream tool compilation; .NET 11 is the unchanged application SDK.
printf '{"sdk":{"version":"10.0.405","rollForward":"disable","allowPrerelease":false}}\n' > "$src/global.json"
(
  cd "$src"
  test "$(dotnet --version)" = 10.0.405
  export NUGET_PACKAGES="$RUNNER_TEMP/stryker-nuget"
  export DOTNET_CLI_HOME="$RUNNER_TEMP/stryker-home"
  project=src/Stryker.CLI/Stryker.CLI/Stryker.CLI.csproj
  # Preserve upstream NU1608 (VisualBasic 4.0.0/Common 5.12.0) as a visible compatibility warning.
  # Security feed/matching warnings remain fatal; no change to Arquitectura build policy.
  dotnet restore "$project" --locked-mode --source https://api.nuget.org/v3/index.json -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905
)

# The managed NuGet lock still names NativeBinaries2.0.324. Its embedded libgit2 1.8.6
# contains CVE-2026-154428; verify the bytes for provenance, NEVER load them.
package="$RUNNER_TEMP/stryker-nuget/libgit2sharp.nativebinaries/2.0.324/libgit2sharp.nativebinaries.2.0.324.nupkg"
echo "c7bb0ed883dc0ed630da41a05f8d97cc5f6d73a6e7d50db3a27d5443bca6bf7e  $package" | sha256sum --check
old="$RUNNER_TEMP/stryker-nuget/libgit2sharp.nativebinaries/2.0.324/runtimes/linux-x64/native/libgit2-5853918.so"
echo "b7d3970367f22564902ec958d0bd4276627113a86cbae2a01c62baecfeff5cea  $old" | sha256sum --check
nm -D --defined-only "$old" | awk '$NF ~ /^git_/ {print $NF}' | sort -u > "$out/original-native-exports.txt"

# Local-only patched ABI 1.8.8. No SSH/HTTPS/NTLM; system zlib + POSIX regex.
# Preserve filename solely for the existing CLR DllImport resolver, not as a version claim.
cmake --version > "$out/cmake.txt"; gcc --version > "$out/gcc.txt"
dpkg-query -W -f='${source:Package}\t${source:Version}\n' libc6 zlib1g | sort -u > "$out/system-source-versions.tsv"
cmake -S "$native" -B "$RUNNER_TEMP/libgit2-build" \
  -DCMAKE_BUILD_TYPE=Release -DBUILD_TESTS=OFF -DBUILD_CLI=OFF \
  -DLIBGIT2_FILENAME=git2-5853918 -DUSE_SSH=OFF -DUSE_HTTPS=OFF -DUSE_NTLMCLIENT=OFF \
  -DUSE_BUNDLED_ZLIB=OFF -DREGEX_BACKEND=regcomp \
  | tee "$out/libgit2-configure.log"
cmake --build "$RUNNER_TEMP/libgit2-build" --parallel 2
new="$RUNNER_TEMP/libgit2-build/libgit2-5853918.so"
test -f "$new"
nm -D --defined-only "$new" | awk '$NF ~ /^git_/ {print $NF}' | sort -u > "$out/patched-native-exports.txt"
comm -23 "$out/original-native-exports.txt" "$out/patched-native-exports.txt" > "$out/missing-native-exports.txt"
test ! -s "$out/missing-native-exports.txt"
readelf -d "$new" > "$out/native-dynamic.txt"
grep -F '[libz.so.1]' "$out/native-dynamic.txt"
if grep -E 'NEEDED.*(ssl|crypto|ssh)' "$out/native-dynamic.txt"; then exit 1; fi
# OSV query actual system library source versions, report and block on any unresolved finding.
jq -Rn '[inputs|split("\t")|{package:{name:.[0],ecosystem:"Ubuntu:24.04:LTS"},version:.[1]}]|{queries:.}' < "$out/system-source-versions.tsv" > "$out/system-osv-queries.json"
curl --fail --silent --show-error --retry 3 --max-time 60 -H 'Content-Type: application/json' --data-binary @"$out/system-osv-queries.json" https://api.osv.dev/v1/querybatch > "$out/system-osv-results.json"
jq -e --argjson count "$(jq '.queries|length' "$out/system-osv-queries.json")" '(.results|length)==$count and all(.results[]; (.vulns // [])|length==0)' "$out/system-osv-results.json" >/dev/null
# Replace unpacked Linux x64 native runtime asset only after locked restore and provenance verification.
# This is an explicitly local source override, not a released package; the .nupkg itself is unchanged.
cp -L "$new" "$old"
cmp "$new" "$old"
sha256sum "$old" > "$out/patched-native.sha256"
# Native probe loads ONLY the newly built and verified patched bytes.
cat > "$RUNNER_TEMP/probe.c" <<'C'
#include <git2.h>
#include <stdio.h>
int main(void) {
  int major=0, minor=0, patch=0;
  if (git_libgit2_init() < 1) return 1;
  git_libgit2_version(&major,&minor,&patch);
  int features=git_libgit2_features();
  printf("Patched libgit2 linked version %d.%d.%d; features=%d\n",major,minor,patch,features);
  git_libgit2_shutdown();
  return major!=1 || minor!=8 || patch!=8 || (features & (GIT_FEATURE_HTTPS | GIT_FEATURE_SSH));
}
C
gcc -I"$native/include" "$RUNNER_TEMP/probe.c" "$old" -Wl,-rpath,"$(dirname "$old")" -o "$RUNNER_TEMP/native-probe"
"$RUNNER_TEMP/native-probe" | tee "$out/native-probe.txt"

(
  cd "$src"
  test "$(dotnet --version)" = 10.0.405
  export NUGET_PACKAGES="$RUNNER_TEMP/stryker-nuget"
  export DOTNET_CLI_HOME="$RUNNER_TEMP/stryker-home"
  dotnet publish src/Stryker.CLI/Stryker.CLI/Stryker.CLI.csproj -c Release --no-restore -p:LibraryRestore=False -o "$cli"
)
echo "751fb010242b0b44e32d84fe7fe0b9ff1da182823b94f59f5c52b001fcfc163b  $asset" | sha256sum --check
cp "$cli/Stryker.CLI.deps.json" "$out/Stryker.CLI.deps.json"
bash tests/mutation/audit-stryker.sh published "$cli/Stryker.CLI.deps.json" "$out"
# Ensure no original platform native binary is present in the runnable tool directory.
published="$cli/runtimes/linux-x64/native/libgit2-5853918.so"
cmp "$old" "$published"
while IFS= read -r -d '' f; do [[ "$f" == "$published" ]] || rm -- "$f"; done < <(find "$cli" -type f \( -name 'libgit2-*' -o -name 'git2-*' \) -print0)
test "$(find "$cli" -type f \( -name 'libgit2-*' -o -name 'git2-*' \) | wc -l)" = 1

# Build the original consumer and test project, using unchanged .NET 11/MTP.
export NUGET_PACKAGES="$RUNNER_TEMP/arch-nuget"
export DOTNET_CLI_HOME="$RUNNER_TEMP/stryker-home"
dotnet --version | grep -Fx 11.0.101
dotnet restore Arquitectura.Tests/Arquitectura.Tests.csproj --source https://api.nuget.org/v3/index.json
dotnet build Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-restore
dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-build --no-restore --filter-class Arquitectura.Tests.Numerics.ScaledNumberTests --report-xunit-xml --results-directory "$out/baseline"
# No credential env or external network when running the tool/mutants. MTP uses loopback.
offline() {
  sudo unshare --net --setuid "$(id -u)" --setgid "$(id -g)" -- env -i HOME="$RUNNER_TEMP/stryker-home" PATH="$PATH" DOTNET_ROOT="$DOTNET_ROOT" DOTNET_CLI_HOME="$RUNNER_TEMP/stryker-home" NUGET_PACKAGES="$NUGET_PACKAGES" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 bash -c 'exec "$@"' bash "$@"
}
# The network namespace must have loopback enabled for MTP's local host; all other interfaces absent.
# Create the namespace and bring up only lo before dropping privileges.
offline_mtp() {
  sudo unshare --net -- bash -c 'ip link set lo up; test "$(ip -o link show | wc -l)" = 1; exec setpriv --reuid "$1" --regid "$2" --clear-groups env -i HOME="$3" PATH="$4" DOTNET_ROOT="$5" DOTNET_CLI_HOME="$3" NUGET_PACKAGES="$6" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "${@:7}"' bash "$(id -u)" "$(id -g)" "$RUNNER_TEMP/stryker-home" "$PATH" "$DOTNET_ROOT" "$NUGET_PACKAGES" "$@"
}
offline dotnet "$cli/Stryker.CLI.dll" --version | tee "$out/stryker-version.txt"
(
  cd Arquitectura.Tests
  offline_mtp dotnet "$cli/Stryker.CLI.dll" --config-file "$root/tests/mutation/stryker-config.json" --skip-version-check --output "$out/mutations" | tee "$out/stryker-run.log"
)
# Fail closed on empty/false-green result, without imposing a mutation score target.
mapfile -t reports < <(find "$out/mutations" -name 'mutation-report.json' -type f)
test "${#reports[@]}" = 1
jq -e '[.files[]?.mutants[]?] as $mutants|($mutants|length)>0 and any($mutants[]; .status=="Killed")' "${reports[0]}" >/dev/null
jq '[.files[]?.mutants[]?]|group_by(.status)|map({status:.[0].status,count:length})' "${reports[0]}" | tee "$out/mutation-status.json"
test -z "$(git status --porcelain --untracked-files=no)"
