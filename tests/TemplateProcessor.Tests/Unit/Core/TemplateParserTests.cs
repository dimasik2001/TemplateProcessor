using TemplateProcessor.Core.Parsers;
using TemplateProcessor.Core.TemplateStructureModels;
using TemplateProcessor.Core.Validators;

namespace TemplateProcessor.Tests.Unit.Core;

public class TemplateParserTests
{
    [Fact]
    public void TryParse_SingleEntity_ReturnsRootWithoutChain()
    {
        var parser = CreateParser();
        Assert.True(parser.TryParse("{{Account}}", out var result));
        Assert.Equal("Account", result.RootName);
        Assert.False(result.IsCollection);
        Assert.Empty(result.PropertiesInvokationChain);
        Assert.Null(result.Format);
    }

    [Fact]
    public void TryParse_ExtractsPropertyChain()
    {
        var parser = CreateParser();
        Assert.True(parser.TryParse("{{Account.Address.City}}", out var result));
        Assert.Equal(new[] { "Address", "City" }, result.PropertiesInvokationChain);
    }

    [Fact]
    public void TryParse_ExtractsFormat()
    {
        var parser = CreateParser();
        Assert.True(parser.TryParse("{{Account.Amount|N2}}", out var result));
        Assert.Equal("Account", result.RootName);
        Assert.Equal("N2", result.Format);
        Assert.Equal(new[] { "Amount" }, result.PropertiesInvokationChain);
    }

    [Fact]
    public void TryParse_DoesNotTrimFormat()
    {
        var parser = CreateParser();
        Assert.True(parser.TryParse("{{Account.Amount | N2}}", out var result));
        Assert.Equal("Account", result.RootName);
        Assert.Equal(new[] { "Amount" }, result.PropertiesInvokationChain);
        Assert.Equal(" N2", result.Format);
    }

    [Fact]
    public void TryParse_CollectionEntity_MarksCollection()
    {
        var parser = CreateParser();
        Assert.True(parser.TryParse("{{person.Name}}", out var result));
        Assert.Equal("person", result.RootName);
        Assert.True(result.IsCollection);
        Assert.Equal(new[] { "Name" }, result.PropertiesInvokationChain);
    }

    [Fact]
    public void TryParse_UnknownRoot_Fails()
    {
        var parser = CreateParser();
        Assert.False(parser.TryParse("{{Unknown.Root}}", out var result));
        Assert.Null(result);
    }

    [Fact]
    public void TryParse_WithoutBraces_Fails()
    {
        var parser = CreateParser();
        Assert.False(parser.TryParse("Account.Name", out var result));
        Assert.Null(result);
    }

    [Fact]
    public void TryParse_EmptyBraces_Fails()
    {
        var parser = CreateParser();
        Assert.False(parser.TryParse("{{}}", out var result));
        Assert.Null(result);
    }

    [Fact]
    public void TryParse_RootWithSpaces_Fails()
    {
        var parser = CreateParser();
        Assert.False(parser.TryParse("{{ Account.Name }}", out var result));
        Assert.Null(result);
    }

    [Fact]
    public void TryParse_EmptyFormat_ThrowsIndexOutOfRange()
    {
        var parser = CreateParser();
        Assert.Throws<IndexOutOfRangeException>(() => parser.TryParse("{{Account.Amount|}}", out _));
    }

    private static TemplateParser CreateParser()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.SingleTemplateEntities["Account"] = new AccountModel { Name = "Іван", Amount = 12.5m };
        descriptor.CollectionTemplateEntities["person"] = new object[0];
        return new TemplateParser(descriptor, new DefaultTemplateValidator());
    }

    private sealed class AccountModel
    {
        public string Name { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }
}