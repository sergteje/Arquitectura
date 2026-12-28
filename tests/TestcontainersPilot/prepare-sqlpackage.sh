#!/usr/bin/env bash
# Approved development-only SqlPackage tool, never redistributed.
set -Eeuo pipefail
umask 077
export DACFX_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
work="${RUNNER_TEMP:?}/tc445-verified-tool"
[[ ! -e "$work" ]]
mkdir "$work"
curl --fail --silent --show-error --location --retry 2 \
  https://api.nuget.org/v3-flatcontainer/microsoft.sqlpackage/170.6.60/microsoft.sqlpackage.170.6.60.nupkg \
  -o "$work/sqlpackage.nupkg"
printf '%s  %s\n' 692542e4bb06776a714e76e048792757348a304f037be7ba55788dbf9f47e5d4 "$work/sqlpackage.nupkg" | sha256sum --check
python3 - "$work/sqlpackage.nupkg" <<'PY'
import base64, hashlib, pathlib, sys, zipfile
path = pathlib.Path(sys.argv[1])
assert path.stat().st_size == 83898615
assert base64.b64encode(hashlib.sha512(path.read_bytes()).digest()).decode() == 'nl45++uJCgLcQrWIJ265zhXR0Rgs6nNksLD6oRyu084D+tQAk8XU0pgpgieEQ1jhRDSAnZjHg3q2AzwO+41vKw=='
with zipfile.ZipFile(path) as z:
    assert z.testzip() is None and '.signature.p7s' in z.namelist()
print('SQLPACKAGE exact archive size/SHA256/SHA512/CRC verified')
PY
printf '%s\n' '{"sdk":{"version":"11.0.101","rollForward":"disable"}}' >"$work/global.json"
(
  cd "$work"
  test "$(dotnet --version)" = 11.0.101
  dotnet nuget verify "$work/sqlpackage.nupkg" --all --certificate-fingerprint 9a1b131bee0605433056a4ea3815478a8e177961a968c6c0027c1093d1feb630
)
echo 'SQLPACKAGE official signature trust PASS'
curl --fail --silent --show-error --location --retry 2 \
  https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.16/dotnet-runtime-10.0.16-linux-x64.tar.gz \
  -o "$work/runtime.tar.gz"
printf '%s  %s\n' b4cd850a1a2e35254220372ee825feca202df3f51d869c14e7b98ea348ee125c3bbc4f6fa41270f73041d3a167cac2010f148aa2e3070c7791eeb75ad706265d "$work/runtime.tar.gz" | sha512sum --check
mkdir "$work/runtime" "$work/tool"
tar --extract --gzip --file "$work/runtime.tar.gz" --directory "$work/runtime" --no-same-owner
python3 - "$work/sqlpackage.nupkg" "$work/tool" <<'PY'
import pathlib, sys, zipfile
root = pathlib.Path(sys.argv[2])
prefix = 'tools/net10.0/any/'
with zipfile.ZipFile(sys.argv[1]) as z:
    for entry in z.infolist():
        if not entry.filename.startswith(prefix) or entry.is_dir():
            continue
        rel = pathlib.PurePosixPath(entry.filename[len(prefix):])
        assert not rel.is_absolute() and '..' not in rel.parts
        target = root.joinpath(*rel.parts)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(z.read(entry))
assert (root / 'sqlpackage.dll').is_file()
PY

rm -f "$work/sqlpackage.nupkg" "$work/runtime.tar.gz"
echo 'VERIFIED PRIVATE SQLPACKAGE TOOL READY'

# SQL160 system reference: 160.2.1 matches the installed SSDT master.dacpac
# byte-for-byte, unlike the newer published models. Development/test license;
# keep this reference in runner temp only (not in repository or artifacts).
curl --fail --silent --show-error --location --retry 2 \
  https://api.nuget.org/v3-flatcontainer/microsoft.sqlserver.dacpacs.master/160.2.1/microsoft.sqlserver.dacpacs.master.160.2.1.nupkg \
  -o "$work/master.nupkg"
printf '%s  %s\n' 1b9e7ee1e36cbb750fd46972b05994d3efd3128916bded78f5be06decb48b748 "$work/master.nupkg" | sha256sum --check
python3 - "$work/master.nupkg" <<'PY'
import base64,hashlib,pathlib,sys,zipfile
p=pathlib.Path(sys.argv[1])
assert p.stat().st_size==211149
assert base64.b64encode(hashlib.sha512(p.read_bytes()).digest()).decode()=='3tvWPf3JQeZXG3FiSIBHJmiN+9FPdfER9u5WAohPzQswGr1/HTRJRHONAou53lnyV8YRGRDVjR+89Tw6IkhVhQ=='
with zipfile.ZipFile(p) as z:
    assert z.testzip() is None and '.signature.p7s' in z.namelist()
print('SQL160 master reference exact archive size/SHA256/SHA512/CRC verified')
PY
(
  cd "$work"
  dotnet nuget verify "$work/master.nupkg" --all --certificate-fingerprint 566a31882be208be4422f7cfd66ed09f5d4524a5994f50ccc8b05ec0528c1353
)
echo 'SQL160 master official signature trust PASS'
mkdir "$work/references"
python3 - "$work/master.nupkg" "$work/references" <<'PY'
import hashlib,io,pathlib,sys,xml.etree.ElementTree as ET,zipfile
with zipfile.ZipFile(sys.argv[1]) as z:
    data=z.read('tools/master.dacpac')
assert len(data)==180809 and hashlib.sha256(data).hexdigest()=='c3db2d40a0d0e15220622c6de723ba8fe6213a23c8bcbcac884212733fc40ccd'
with zipfile.ZipFile(io.BytesIO(data)) as z:
    assert z.testzip() is None
    model=z.read('model.xml')
    assert hashlib.sha256(model).hexdigest()=='6106cef26c2d25b3ed0789d34cd847406ce5701702e67f49262997647c399850'
    root=ET.fromstring(model)
    assert root.attrib['DspName']=='Microsoft.Data.Tools.Schema.Sql.Sql160DatabaseSchemaProvider'
    assert len(root.findall('.//{*}Model/{*}Element'))==2513
    assert b'<ContainsExportedData>true' not in z.read('Origin.xml')
(pathlib.Path(sys.argv[2])/'master.dacpac').write_bytes(data)
print('SQL160 MASTER EXACT INSTALLED SSDT BINARY/MODEL PASS')
PY
rm -f "$work/master.nupkg"
