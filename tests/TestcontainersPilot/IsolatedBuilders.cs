using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using Testcontainers.MsSql;
using Testcontainers.Redis;

namespace Arquitectura.TestcontainersPilot;

// The official MsSqlBuilder always requests a dynamic published port. Internal-only
// Docker bridges intentionally do not map it, and its mandatory readiness check
// consequently times out. Use the same public MsSqlContainer and configuration
// with the standard Testcontainers builder, but never request a host port.
internal sealed class IsolatedMsSqlBuilder : ContainerBuilder<IsolatedMsSqlBuilder, MsSqlContainer, MsSqlConfiguration>
{
    public IsolatedMsSqlBuilder(string image, string password)
        : this(new MsSqlConfiguration(MsSqlBuilder.DefaultDatabase, MsSqlBuilder.DefaultUsername, password))
    {
        DockerResourceConfiguration = Init()
            .WithImage(image)
            .WithEnvironment("ACCEPT_EULA", "Y")
            .WithEnvironment("MSSQL_SA_PASSWORD", password)
            .WithEnvironment("SQLCMDPASSWORD", password)
            .WithEnvironment("SQLCMDUSER", MsSqlBuilder.DefaultUsername)
            .WithEnvironment("SQLCMDDBNAME", MsSqlBuilder.DefaultDatabase)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
                new[] { "/opt/mssql-tools18/bin/sqlcmd", "-S", "tcp:127.0.0.1,1433", "-U", "sa", "-C", "-b", "-l", "5", "-Q", "SET NOCOUNT ON; SELECT 1;" },
                options => options.WithTimeout(TimeSpan.FromMinutes(3))))
            .DockerResourceConfiguration;
    }

    private IsolatedMsSqlBuilder(MsSqlConfiguration configuration) : base(configuration)
    {
        DockerResourceConfiguration = configuration;
    }

    protected override MsSqlConfiguration DockerResourceConfiguration { get; }

    public override MsSqlContainer Build()
    {
        Validate();
        return new MsSqlContainer(DockerResourceConfiguration);
    }

    protected override IsolatedMsSqlBuilder Clone(IResourceConfiguration<CreateContainerParameters> configuration) =>
        Merge(DockerResourceConfiguration, new MsSqlConfiguration(configuration));

    protected override IsolatedMsSqlBuilder Clone(IContainerConfiguration configuration) =>
        Merge(DockerResourceConfiguration, new MsSqlConfiguration(configuration));

    protected override IsolatedMsSqlBuilder Merge(MsSqlConfiguration oldValue, MsSqlConfiguration newValue) =>
        new(new MsSqlConfiguration(oldValue, newValue));
}

// RedisBuilder has the same mandatory published port; use its public typed
// container/configuration on the internal-only bridge instead.
internal sealed class IsolatedRedisBuilder : ContainerBuilder<IsolatedRedisBuilder, RedisContainer, RedisConfiguration>
{
    public IsolatedRedisBuilder(string image, string password) : this(new RedisConfiguration())
    {
        DockerResourceConfiguration = Init()
            .WithImage(image)
            .WithEnvironment("REDISCLI_AUTH", password)
            .WithCommand("redis-server", "--requirepass", password, "--save", "", "--appendonly", "no")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
                new[] { "redis-cli", "ping" }, options => options.WithTimeout(TimeSpan.FromMinutes(2))))
            .DockerResourceConfiguration;
    }

    private IsolatedRedisBuilder(RedisConfiguration configuration) : base(configuration)
    {
        DockerResourceConfiguration = configuration;
    }

    protected override RedisConfiguration DockerResourceConfiguration { get; }

    public override RedisContainer Build()
    {
        Validate();
        return new RedisContainer(DockerResourceConfiguration);
    }

    protected override IsolatedRedisBuilder Clone(IResourceConfiguration<CreateContainerParameters> configuration) =>
        Merge(DockerResourceConfiguration, new RedisConfiguration(configuration));

    protected override IsolatedRedisBuilder Clone(IContainerConfiguration configuration) =>
        Merge(DockerResourceConfiguration, new RedisConfiguration(configuration));

    protected override IsolatedRedisBuilder Merge(RedisConfiguration oldValue, RedisConfiguration newValue) =>
        new(new RedisConfiguration(oldValue, newValue));
}
