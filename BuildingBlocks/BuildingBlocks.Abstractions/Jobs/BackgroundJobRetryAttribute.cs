namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>Declares the retry policy for a background job method.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class BackgroundJobRetryAttribute : Attribute
{
    /// <summary>Gets or sets the number of retry attempts after the first failure.</summary>
    public int Attempts { get; set; }

    /// <summary>Gets or sets the explicit delays in seconds between retries.</summary>
    public int[]? DelaysInSeconds { get; set; }
}
