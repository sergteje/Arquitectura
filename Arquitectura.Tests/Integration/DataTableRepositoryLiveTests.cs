using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Modules.DataTable.Contracts;
using Modules.DataTable.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Exercises the public Dapper repository against the isolated deployed SQL procedures.</summary>
public sealed class DataTableRepositoryLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_LIVE_INTEGRATION") == "1";

    [Fact(Skip = "Requires the isolated live integration service.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task DefinitionsAndViews_PreserveMappingOwnershipDefaultsAndConflictOutcomes()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var token = TestContext.Current.CancellationToken;
        var repository = new DataTableRepository(
            new DbConnectionFactory(Options.Create(new DatabaseOptions { ConnectionString = connectionString })),
            NullLogger<DataTableRepository>.Instance);
        const string table = "WeatherForecasts";
        var owner = Random.Shared.Next(1_000_000, int.MaxValue);
        var viewer = owner == int.MaxValue - 1 ? owner - 1 : owner + 1;
        var prefix = $"qa484-{Guid.NewGuid():N}";
        var sharedName = prefix + "-shared";
        var privateName = prefix + "-private";
        var renamed = prefix + "-renamed";
        var configuration = new DataTableViewConfigurationDto
        {
            Search = "fixture",
            Sorting = [new() { Id = "Date", Desc = true }],
            GroupBy = ["Summary"],
            Density = "compact",
            PageSize = 10,
        };

        var summaries = (await repository.GetDefinitionsAsync(token)).ShouldSucceed();
        var summary = summaries.Single(x => x.TableKey == table);
        var definition = (await repository.GetDefinitionAsync(table, token)).ShouldSucceed();
        summary.Should().Be(new DataTableDefinitionSummaryDto(table, definition.Title, definition.Description, definition.DefinitionVersion));
        summary.Title.Should().NotBeNullOrWhiteSpace();
        summary.DefinitionVersion.Should().BePositive();
        summaries.Should().NotContain(x => x.TableKey == "LabRequests");
        // Random synthetic actor IDs have no user FK, but must not already own preferences or views.
        (await repository.GetUserViewsAsync(owner, table, token)).ShouldSucceed().Should().NotContain(x => x.IsOwner);
        (await repository.GetUserViewsAsync(viewer, table, token)).ShouldSucceed().Should().NotContain(x => x.IsOwner);
        var empty = (await repository.GetUserPreferencesAsync(owner, table, token)).ShouldSucceed();
        empty.Revision.Should().Be(0);
        empty.Preferences.Should().BeNull();

        await using var cleanupConnection = new SqlConnection(connectionString);
        await cleanupConnection.OpenAsync(token);
        await using var historyCheck = cleanupConnection.CreateCommand();
        historyCheck.CommandText = "SELECT COUNT(*) FROM dbo.UserTablePreferencesHistory WHERE UserId=@Owner";
        historyCheck.Parameters.AddWithValue("@Owner", owner);
        (await historyCheck.ExecuteScalarAsync(token)).Should().Be(0);

        try
        {
            var shared = (await repository.CreateUserViewAsync(owner, table, sharedName, "shared fixture", configuration,
                true, true, token)).ShouldSucceed();
            shared.Id.Should().BePositive();
            shared.TableKey.Should().Be(table);
            shared.Name.Should().Be(sharedName);
            shared.Description.Should().Be("shared fixture");
            shared.Configuration.Should().BeEquivalentTo(configuration);
            shared.IsOwner.Should().BeTrue();
            shared.IsDefault.Should().BeTrue();
            shared.IsShared.Should().BeTrue();
            shared.CreatedAt.Should().NotBeNull();
            shared.UpdatedAt.Should().NotBeNull();

            var privateView = (await repository.CreateUserViewAsync(owner, table, privateName, null, new(),
                false, false, token)).ShouldSucceed();
            privateView.Description.Should().BeNull();
            privateView.IsDefault.Should().BeFalse();
            privateView.IsShared.Should().BeFalse();
            privateView.Configuration.Should().BeEquivalentTo(new DataTableViewConfigurationDto());

            var visible = (await repository.GetUserViewByIdAsync(viewer, shared.Id, token)).ShouldSucceed();
            visible.Should().BeEquivalentTo(shared with { IsOwner = false, IsDefault = false });
            (await repository.GetUserViewsAsync(viewer, table, token)).ShouldSucceed().Where(x => x.Name.StartsWith(prefix, StringComparison.Ordinal))
                .Should().ContainSingle().Which.Should().BeEquivalentTo(visible);
            (await repository.GetUserViewByIdAsync(viewer, privateView.Id, token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");

            (await repository.CreateUserViewAsync(owner, table, sharedName, null, new(), false, false, token))
                .ShouldFail().Code.Should().Be("VIEW_NAME_CONFLICT");
            (await repository.UpdateUserViewAsync(owner, shared.Id, privateName, null, new(), false, token))
                .ShouldFail().Code.Should().Be("VIEW_NAME_CONFLICT");
            (await repository.UpdateUserViewAsync(viewer, shared.Id, renamed, null, new(), false, token))
                .ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
            (await repository.SetDefaultUserViewAsync(viewer, shared.Id, token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
            (await repository.DeleteUserViewAsync(viewer, shared.Id, token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
            (await repository.GetUserViewByIdAsync(owner, shared.Id, token)).ShouldSucceed().Should().BeEquivalentTo(shared);

            var updated = (await repository.UpdateUserViewAsync(owner, shared.Id, renamed, null, new(), false, token)).ShouldSucceed();
            updated.Name.Should().Be(renamed);
            updated.IsOwner.Should().BeTrue();
            updated.IsDefault.Should().BeTrue();
            updated.IsShared.Should().BeFalse();
            updated.Description.Should().BeNull();
            updated.Configuration.Should().BeEquivalentTo(new DataTableViewConfigurationDto());
            (await repository.GetUserViewByIdAsync(viewer, updated.Id, token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
            var changedDefault = (await repository.SetDefaultUserViewAsync(owner, privateView.Id, token)).ShouldSucceed();
            changedDefault.IsDefault.Should().BeTrue();
            var own = (await repository.GetUserViewsAsync(owner, table, token)).ShouldSucceed().Where(x => x.IsOwner).ToArray();
            own.Should().HaveCount(2);
            own.Where(x => x.IsDefault).Should().ContainSingle(x => x.Id == privateView.Id);
            (await repository.DeleteUserViewAsync(owner, shared.Id, token)).IsSuccess.Should().BeTrue();
            (await repository.GetUserViewByIdAsync(owner, shared.Id, token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");

            var preferences = new DataTablePreferencesDto { Density = "compact", PageSize = 10 };
            (await repository.SaveUserPreferencesAsync(owner, table, 1, 0, preferences, token)).ShouldSucceed().Revision.Should().Be(1);
            (await repository.DeleteUserPreferencesAsync(owner, table, token)).IsSuccess.Should().BeTrue();
            var reset = (await repository.GetUserPreferencesAsync(owner, table, token)).ShouldSucceed();
            reset.Revision.Should().Be(0);
            reset.Preferences.Should().BeNull();
        }
        finally
        {
            // Delete only this isolated synthetic owner/table/prefix; no seed or other test rows.
            await using var cleanup = cleanupConnection.CreateCommand();
            cleanup.CommandText = """
                DECLARE @TableId INT=(SELECT Id FROM dbo.TableDefinitions WHERE TableKey=@TableKey);
                DELETE FROM dbo.UserTableViews WHERE UserId=@Owner AND TableId=@TableId AND OrganizationId IS NULL AND AccessMask=0 AND Name LIKE @NamePrefix;
                DELETE FROM dbo.UserTablePreferences WHERE UserId=@Owner AND TableId=@TableId AND OrganizationId IS NULL AND AccessMask=0;
                DELETE FROM dbo.UserTablePreferencesHistory WHERE UserId=@Owner AND TableId=@TableId AND OrganizationId IS NULL AND AccessMask=0;
                """;
            cleanup.Parameters.AddWithValue("@Owner", owner);
            cleanup.Parameters.AddWithValue("@TableKey", table);
            cleanup.Parameters.AddWithValue("@NamePrefix", prefix + "%");
            await cleanup.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
