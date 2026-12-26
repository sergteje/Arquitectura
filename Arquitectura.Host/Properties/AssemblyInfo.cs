using System.Runtime.CompilerServices;

// Allows the consumer tests to exercise the internal source-generated DI
// registration without exposing it through the application's public surface.
[assembly: InternalsVisibleTo("Arquitectura.Tests")]
