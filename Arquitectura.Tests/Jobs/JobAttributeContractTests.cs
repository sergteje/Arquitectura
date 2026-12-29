using System.Reflection;
using BuildingBlocks.Abstractions.Jobs;
using Xunit;

namespace Arquitectura.Tests.Jobs;

public sealed class JobAttributeContractTests
{
    [Fact]
    public void Attributes_PreserveDefaultAndExplicitSchedulingPolicy()
    {
        Assert.Equal(300, new DisableConcurrentJobExecutionAttribute().TimeoutInSeconds);
        Assert.Equal(120, new DisableConcurrentJobExecutionAttribute(120).TimeoutInSeconds);

        var retry = new BackgroundJobRetryAttribute();
        Assert.Equal(0, retry.Attempts);
        Assert.Null(retry.DelaysInSeconds);
        retry.Attempts = 3;
        retry.DelaysInSeconds = [10, 20];
        Assert.Equal(3, retry.Attempts);
        Assert.Equal(new[] { 10, 20 }, retry.DelaysInSeconds);
    }

    [Fact]
    public void SchedulingMarkers_AreMethodOnlyAndDoNotImplicitlyPropagate()
    {
        foreach (var attributeType in new[]
        {
            typeof(BackgroundJobEventExcludedAttribute),
            typeof(BackgroundJobRetryAttribute),
            typeof(DisableConcurrentJobExecutionAttribute)
        })
        {
            var usage = Assert.IsType<AttributeUsageAttribute>(attributeType.GetCustomAttribute<AttributeUsageAttribute>());
            Assert.Equal(AttributeTargets.Method, usage.ValidOn);
            Assert.False(usage.AllowMultiple);
            Assert.False(usage.Inherited);
        }
    }
}
