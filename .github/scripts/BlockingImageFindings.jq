# Inputs: exceptions (array of exact temporary Caddy binary tuples), today (UTC ISO date).
# Keep the raw Trivy report; output only findings that block the gate.
if (.Results | type != "array" or length == 0) then error("Missing Trivy results") else
  [.Results[]? as $result | $result.Vulnerabilities[]? as $v
    | select(($v.Severity == "HIGH" or $v.Severity == "CRITICAL") and (($v.FixedVersion // "") | length > 0))
    | select(($v.Severity == "HIGH" and $result.Target == "usr/bin/caddy" and $result.Type == "gobinary"
        and any($exceptions[];
          .target == $result.Target and .type == $result.Type and .advisory == $v.VulnerabilityID
          and .package == $v.PkgName and .installedVersion == $v.InstalledVersion and .expires >= $today)) | not)
    | {target: $result.Target, advisory: $v.VulnerabilityID, package: $v.PkgName,
       installed: $v.InstalledVersion, fixed: $v.FixedVersion, severity: $v.Severity}]
end
