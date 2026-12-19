using FluentAssertions;
using FluentValidation.TestHelper;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Validators;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableValidationTests
{
    private readonly SaveDataTableConfigCommandValidator _saveValidator = new();

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void SaveConfig_PageSizeOutsideSharedRange_Fails(int pageSize)
    {
        var command = new SaveDataTableConfigCommand(
            "WeatherForecasts",
            UserId: 1,
            new SaveDataTableConfigRequestDto { PageSize = pageSize });

        _saveValidator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Config.PageSize);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void SaveConfig_PageSizeWithinSharedRange_Passes(int pageSize)
    {
        var command = new SaveDataTableConfigCommand(
            "WeatherForecasts",
            UserId: 1,
            new SaveDataTableConfigRequestDto { PageSize = pageSize });

        _saveValidator.TestValidate(command).IsValid.Should().BeTrue();
    }

    private readonly GetDataTableDataQueryValidator _dataValidator = new();

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void GetData_PageSizeOutsideSharedRange_Fails(int pageSize)
    {
        var query = new GetDataTableDataQuery(
            "WeatherForecasts",
            new DataTableRequestDto { Page = 1, PageSize = pageSize });

        _dataValidator.TestValidate(query).ShouldHaveValidationErrorFor(x => x.Request.PageSize);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void GetData_PageSizeWithinSharedRange_Passes(int pageSize)
    {
        var query = new GetDataTableDataQuery(
            "WeatherForecasts",
            new DataTableRequestDto { Page = 1, PageSize = pageSize });

        _dataValidator.TestValidate(query).IsValid.Should().BeTrue();
    }

    [Fact]
    public void ColumnConfigDto_DoesNotExposeFilterOptionsSource()
    {
        typeof(ColumnConfigDto).GetProperty("FilterOptionsSource").Should().BeNull();
    }
}
