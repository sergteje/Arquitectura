using System.Diagnostics;
using Arquitectura.Host.Web.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class CorrelationIdMiddlewareTests
{
    private const string HeaderName = "X-Correlation-Id";
    private const string CorrelationKey = "CorrelationId";

    [Fact]
    public async Task SuppliedIdentifier_PropagatesThroughResponseItemsAndActiveW3cScope()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using var activity = new Activity("correlation-test").SetIdFormat(ActivityIdFormat.W3C).Start();
            var context = new DefaultHttpContext();
            context.Request.Headers[HeaderName] = "synthetic-correlation-01";
            var logger = new ScopeLogger();
            var calls = 0;
            var middleware = new CorrelationIdMiddleware(async actual =>
            {
                await Task.Yield();
                calls++;
                Assert.Same(context, actual);
                Assert.Equal("synthetic-correlation-01", actual.Response.Headers[HeaderName].ToString());
                Assert.Equal("synthetic-correlation-01", actual.Items[CorrelationKey]);
                var scope = Assert.Single(logger.Scopes);
                Assert.Equal(0, scope.Disposals);
                Assert.Equal("synthetic-correlation-01", scope.Fields[CorrelationKey]);
                Assert.Equal(activity.TraceId.ToString(), scope.Fields["TraceId"]);
                Assert.Equal(activity.SpanId.ToString(), scope.Fields["SpanId"]);
                Assert.Same(activity, Activity.Current);
            }, logger);

            await middleware.InvokeAsync(context);

            Assert.Equal(1, calls);
            Assert.Equal(1, Assert.Single(logger.Scopes).Disposals);
            Assert.Same(activity, Activity.Current);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MissingOrBlankIdentifier_CreatesDistinctGuidAndNullTraceFields(string? supplied)
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            var logger = new ScopeLogger();
            var middleware = new CorrelationIdMiddleware(actual =>
            {
                var scope = logger.Scopes[^1];
                Assert.Equal(0, scope.Disposals);
                var value = Assert.IsType<string>(actual.Items[CorrelationKey]);
                Assert.True(Guid.TryParse(value, out var guid));
                Assert.NotEqual(Guid.Empty, guid);
                Assert.Equal(value, actual.Response.Headers[HeaderName].ToString());
                Assert.Equal(value, scope.Fields[CorrelationKey]);
                Assert.Null(scope.Fields["TraceId"]);
                Assert.Null(scope.Fields["SpanId"]);
                return Task.CompletedTask;
            }, logger);
            var first = Context(supplied);
            var second = Context(supplied);

            await middleware.InvokeAsync(first);
            await middleware.InvokeAsync(second);

            Assert.NotEqual(first.Response.Headers[HeaderName].ToString(), second.Response.Headers[HeaderName].ToString());
            Assert.Collection(logger.Scopes, scope => Assert.Equal(1, scope.Disposals), scope => Assert.Equal(1, scope.Disposals));
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public async Task DownstreamFailure_PropagatesOriginalExceptionAndDisposesScope()
    {
        var context = Context("downstream-correlation");
        var logger = new ScopeLogger();
        var expected = new InvalidOperationException("synthetic downstream fixture failure");
        var middleware = new CorrelationIdMiddleware(async actual =>
        {
            await Task.Yield();
            Assert.Equal("downstream-correlation", actual.Items[CorrelationKey]);
            Assert.Equal(0, Assert.Single(logger.Scopes).Disposals);
            throw expected;
        }, logger);

        var caught = await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        Assert.Same(expected, caught);
        Assert.Equal("downstream-correlation", context.Response.Headers[HeaderName].ToString());
        Assert.Equal(1, Assert.Single(logger.Scopes).Disposals);
    }

    [Fact]
    public async Task RegistrationExtension_ComposesDirectInMemoryPipeline()
    {
        var logger = new ScopeLogger();
        using var services = new ServiceCollection().AddSingleton<ILogger<CorrelationIdMiddleware>>(logger).BuildServiceProvider();
        var builder = new ApplicationBuilder(services);
        Assert.Same(builder, builder.UseCorrelationId());
        var calls = 0;
        builder.Run(context =>
        {
            calls++;
            Assert.Equal("registered-correlation", context.Items[CorrelationKey]);
            return Task.CompletedTask;
        });
        var pipeline = builder.Build();
        var context = Context("registered-correlation");

        await pipeline(context);

        Assert.Equal(1, calls);
        Assert.Equal("registered-correlation", context.Response.Headers[HeaderName].ToString());
        Assert.Equal(1, Assert.Single(logger.Scopes).Disposals);
    }

    private static DefaultHttpContext Context(string? supplied)
    {
        var context = new DefaultHttpContext();
        if (supplied is not null)
            context.Request.Headers[HeaderName] = supplied;
        return context;
    }

    private sealed class CapturedScope(IReadOnlyDictionary<string, object?> fields) : IDisposable
    {
        public IReadOnlyDictionary<string, object?> Fields { get; } = fields;
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
    }

    private sealed class ScopeLogger : ILogger<CorrelationIdMiddleware>
    {
        public List<CapturedScope> Scopes { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            var scope = new CapturedScope(Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(state));
            Scopes.Add(scope);
            return scope;
        }
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) { }
    }
}
