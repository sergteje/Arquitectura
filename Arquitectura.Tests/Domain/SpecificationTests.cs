using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Abstractions.Specifications;
using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Domain;

public class SpecificationTests
{
    [Fact]
    public void IsSatisfiedBy_WhenTrue_ShouldReturnTrue()
    {
        // Arrange
        var spec = new TestSpecification(x => x.Name == "test");
        var entity = new TestItem { Name = "test" };

        // Act & Assert
        spec.IsSatisfiedBy(entity).Should().BeTrue();
    }

    [Fact]
    public void IsSatisfiedBy_WhenFalse_ShouldReturnFalse()
    {
        // Arrange
        var spec = new TestSpecification(x => x.Name == "test");
        var entity = new TestItem { Name = "other" };

        // Act & Assert
        spec.IsSatisfiedBy(entity).Should().BeFalse();
    }

    [Fact]
    public void And_ShouldCombineSpecifications()
    {
        // Arrange
        var spec1 = new TestSpecification(x => x.Name == "test");
        var spec2 = new TestSpecification(x => x.Value > 10);
        var combined = spec1 & spec2;

        // Act & Assert
        combined.IsSatisfiedBy(new TestItem { Name = "test", Value = 20 }).Should().BeTrue();
        combined.IsSatisfiedBy(new TestItem { Name = "test", Value = 5 }).Should().BeFalse();
    }

    [Fact]
    public void Or_ShouldReturnTrueIfAnyMatches()
    {
        // Arrange
        var spec1 = new TestSpecification(x => x.Name == "test");
        var spec2 = new TestSpecification(x => x.Value > 10);
        var combined = spec1 | spec2;

        // Act & Assert
        combined.IsSatisfiedBy(new TestItem { Name = "other", Value = 20 }).Should().BeTrue();
    }

    [Fact]
    public void NoneSpecificationAcceptsAnyInstance()
    {
        var spec = new NoneSpecification<TestItem>();
        spec.IsSatisfiedBy(new TestItem()).Should().BeTrue();
        spec.IsSatisfiedBy(new TestItem { Name = "different", Value = -5 }).Should().BeTrue();
    }

    [Fact]
    public void Not_ShouldInvertSpecification()
    {
        // Arrange
        var spec = new TestSpecification(x => x.Name == "test");
        var inverted = !spec;

        // Act & Assert
        inverted.IsSatisfiedBy(new TestItem { Name = "other" }).Should().BeTrue();
        inverted.IsSatisfiedBy(new TestItem { Name = "test" }).Should().BeFalse();
    }
}

public class PaginatedResultTests
{
    [Fact]
    public void PaginationRequestDefaultsAndSkipUseLongArithmetic()
    {
        var initial = new PaginationRequest();
        initial.Page.Should().Be(1);
        initial.PageSize.Should().Be(10);
        initial.Skip.Should().Be(0L);
        new PaginationRequest { Page = 3, PageSize = 7 }.Skip.Should().Be(14L);
        new PaginationRequest { Page = int.MaxValue, PageSize = int.MaxValue }
            .Skip.Should().Be(4611686011984936962L);
    }

    [Fact]
    public void PaginatedResponsePreservesItemsAndCalculatesPartialAndEmptyPages()
    {
        var items = new List<TestItem> { new() { Name = "row" } };
        var middle = PaginatedResponse<TestItem>.Create(items, 2, 10, 21);
        middle.Items.Should().BeSameAs(items);
        middle.Page.Should().Be(2);
        middle.PageSize.Should().Be(10);
        middle.TotalCount.Should().Be(21);
        middle.TotalPages.Should().Be(3);
        middle.HasNextPage.Should().BeTrue();
        middle.HasPreviousPage.Should().BeTrue();

        var last = PaginatedResponse<TestItem>.Create(items, 3, 10, 21);
        last.HasNextPage.Should().BeFalse();
        last.HasPreviousPage.Should().BeTrue();
        var empty = PaginatedResponse<TestItem>.Create([], 1, 10, 0);
        empty.Items.Should().BeEmpty();
        empty.TotalPages.Should().Be(0);
        empty.HasNextPage.Should().BeFalse();
        empty.HasPreviousPage.Should().BeFalse();
    }

    [Fact]
    public void PaginatedResultCalculatesPartialPagesAndPreviousPage()
    {
        var partial = new PaginatedResult<TestItem> { TotalCount = 21, Page = 2, PageSize = 10 };
        partial.Items.Should().BeEmpty();
        partial.TotalPages.Should().Be(3);
        partial.HasPreviousPage.Should().BeTrue();
        partial.HasNextPage.Should().BeTrue();
        var empty = new PaginatedResult<TestItem> { TotalCount = 0, Page = 1, PageSize = 10 };
        empty.TotalPages.Should().Be(0);
        empty.HasPreviousPage.Should().BeFalse();
        empty.HasNextPage.Should().BeFalse();
    }

    [Fact]
    public void TotalPages_ShouldCalculateCorrectly()
    {
        // Arrange
        var result = new PaginatedResult<TestItem>
        {
            TotalCount = 50,
            Page = 1,
            PageSize = 10
        };

        // Act & Assert
        result.TotalPages.Should().Be(5);
    }

    [Fact]
    public void HasNextPage_WhenNotLastPage_ShouldBeTrue()
    {
        // Arrange
        var result = new PaginatedResult<TestItem>
        {
            TotalCount = 50,
            Page = 1,
            PageSize = 10
        };

        // Act & Assert
        result.HasNextPage.Should().BeTrue();
    }

    [Fact]
    public void HasNextPage_WhenLastPage_ShouldBeFalse()
    {
        // Arrange
        var result = new PaginatedResult<TestItem>
        {
            TotalCount = 50,
            Page = 5,
            PageSize = 10
        };

        // Act & Assert
        result.HasNextPage.Should().BeFalse();
    }

    [Fact]
    public void HasPreviousPage_WhenFirstPage_ShouldBeFalse()
    {
        // Arrange
        var result = new PaginatedResult<TestItem>
        {
            TotalCount = 50,
            Page = 1,
            PageSize = 10
        };

        // Act & Assert
        result.HasPreviousPage.Should().BeFalse();
    }
}

// Test helpers
internal class TestItem
{
    public string? Name { get; set; }
    public int Value { get; set; }
}

internal class TestSpecification : Specification<TestItem>
{
    private readonly Func<TestItem, bool> _predicate;

    public TestSpecification(Func<TestItem, bool> predicate)
    {
        _predicate = predicate;
    }

    public override Expression<Func<TestItem, bool>> ToExpression()
    {
        return item => _predicate(item);
    }
}