namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>
/// Excludes a job method from lifecycle notifications, for example notification jobs that would
/// otherwise notify about their own execution and loop.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class BackgroundJobEventExcludedAttribute : Attribute
{
}
