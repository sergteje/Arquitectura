# ResulTus strict mapper coverage (#253)

Enable the published Mapper/SourceGenerators 1.3.0 opt-ins in the existing Weather mapper. Base `9448e1b5c37322bc86687857d8a4f3c751ca70ba`. Both class-level policies are explicitly enabled; no per-method opt-out or ignored source is added. `Id` and `Version` remain the explicitly ignored targets, assigned by persistence. `TemperatureF` remains computed, read-only and outside writable-target coverage.

After #255 the method still declares `CreateWeatherForecastRequest` with three readable root properties. The derived `UpdateWeatherForecastRequest.ExpectedVersion` is extracted separately by the endpoint into the command and parsed in the handler for the atomic CAS persistence operation. It is not a declared mapper source member and must never be copied into the persistence DTO's returned `Version`. No source/target ignore or contract change is introduced.

Tests exercise generated mapping for positive, negative and zero Celsius, default identity and rowversion, calculated Fahrenheit, and a derived update request whose ExpectedVersion stays separate. Verify both strict policies and exactly the pre-existing two target exclusions. The published ResulTus generator already checks negative diagnostics; normal Arquitectura build runs with warning-as-error and the generator enforces coverage of the actual mapper. No runtime reflection in production, no new library or analyzer dependency.

Full exact-head CI remains the gate. No SQL, DTO/API, frontend, package or deploy changes. Preserve branches.
