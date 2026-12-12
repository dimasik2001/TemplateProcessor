using TemplateProcessor.Core.TemplateStructureModels;

namespace TemplateProcessor.Tests.Unit.Core;

public class TemplateDescriptorTests
{
    [Fact]
    public void AddIndexesForAllCollections_AddsZeroBasedIndexes()
    {
        var descriptor = DescriptorWithCollections();
        descriptor.AddIndexesForAllCollections();
        AssertIndexes(descriptor, "items", 0, 1, 2);
    }

    [Fact]
    public void AddIndexesForAllCollections_UsesConverter()
    {
        var descriptor = DescriptorWithCollections();
        descriptor.AddIndexesForAllCollections(index => index + 1);
        AssertIndexes(descriptor, "items", 1, 2, 3);
    }

    [Fact]
    public void AddIndexesForAllCollections_SkipsKeysThatAlreadyHaveIndexes()
    {
        var descriptor = DescriptorWithCollections();
        descriptor.AddIndexesForAllCollections();
        descriptor.CollectionTemplateEntities["items"] = new[] { "x" };
        descriptor.AddIndexesForAllCollections();
        AssertIndexes(descriptor, "items", 0);
        Assert.False(descriptor.CollectionTemplateEntities.ContainsKey("items_index_index"));
    }

    [Fact]
    public void AddIndexForCollectionByKey_AddsSingleIndex()
    {
        var descriptor = DescriptorWithCollections();
        descriptor.AddIndexForCollectionByKey("items", index => $"№{index}");
        Assert.Equal(new object?[] { "№0", "№1", "№2" }, descriptor.CollectionTemplateEntities["items_index"]);
    }

    [Fact]
    public void AddIndexesForAllCollections_HandlesEmptyCollection()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.CollectionTemplateEntities["empty"] = Array.Empty<object>();
        descriptor.AddIndexesForAllCollections();
        Assert.Empty(descriptor.CollectionTemplateEntities["empty_index"]);
    }

    [Fact]
    public void AddIndexesForAllCollections_WithoutCollections_DoesNothing()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.AddIndexesForAllCollections();
        Assert.Empty(descriptor.CollectionTemplateEntities);
    }

    private static TemplateDescriptor DescriptorWithCollections()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.SingleTemplateEntities["Account"] = new AccountModel { Name = "Іван" };
        descriptor.CollectionTemplateEntities["items"] = new[] { "a", "b", "c" };
        return descriptor;
    }

    private static void AssertIndexes(TemplateDescriptor descriptor, string key, params object[] expected)
    {
        Assert.Equal(expected, descriptor.CollectionTemplateEntities[key + "_index"]);
    }

    private sealed class AccountModel
    {
        public string Name { get; set; } = string.Empty;
    }
}