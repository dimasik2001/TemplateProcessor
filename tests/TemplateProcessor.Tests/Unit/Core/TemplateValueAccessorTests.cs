using System.Globalization;
using TemplateProcessor.Core.Processor;
using TemplateProcessor.Core.TemplateStructureModels;

namespace TemplateProcessor.Tests.Unit.Core;

public class TemplateValueAccessorTests
{
    [Fact]
    public void GetValue_RootEntity_ReturnsItself()
    {
        var account = CreateAccessor().GetValue("{{Account}}");
        Assert.IsType<AccountModel>(account);
        Assert.Equal("Іван", ((AccountModel)account).Name);
    }

    [Fact]
    public void GetValue_Property_ReturnsPropertyValue()
    {
        Assert.Equal("Іван", CreateAccessor().GetValue("{{Account.Name}}"));
    }

    [Fact]
    public void GetValue_NestedChain_ReturnsDeepProperty()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.SingleTemplateEntities["Account"] = new AccountModel
        {
            Company = new CompanyModel { Name = "Рога й копита" }
        };
        var accessor = new DefaultTemplateValueAccessor(descriptor);
        Assert.Equal("Рога й копита", accessor.GetValue("{{Account.Company.Name}}"));
    }

    [Fact]
    public void GetValue_MissingProperty_ReturnsNull()
    {
        Assert.Null(CreateAccessor().GetValue("{{Account.Missing}}"));
    }

    [Fact]
    public void GetValue_ChainThroughNull_ReturnsNull()
    {
        Assert.Null(CreateAccessor().GetValue("{{Account.Company.Name}}"));
    }

    [Fact]
    public void GetValue_FormatsFormattableValue()
    {
        WithInvariantCulture(() =>
            Assert.Equal("1,234.56", CreateAccessor().GetValue("{{Account.Amount|N2}}")));
    }

    [Fact]
    public void GetValue_FormatOnNonFormattable_ReturnsValue()
    {
        Assert.Equal("Іван", CreateAccessor().GetValue("{{Account.Name|N2}}"));
    }

    [Fact]
    public void GetValue_NullEntity_ReturnsNull()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.SingleTemplateEntities["nothing"] = null!;
        Assert.Null(new DefaultTemplateValueAccessor(descriptor).GetValue("{{nothing}}"));
    }

    [Fact]
    public void GetValue_CollectionRoot_ThrowsMemberAccess()
    {
        Assert.Throws<MemberAccessException>(() => CreateAccessor().GetValue("{{person}}"));
    }

    [Fact]
    public void GetValue_UnknownRoot_ThrowsArgument()
    {
        Assert.Throws<ArgumentException>(() => CreateAccessor().GetValue("{{Unknown.Root}}"));
    }

    [Fact]
    public void GetValue_TemplateWithSpaces_ThrowsArgument()
    {
        Assert.Throws<ArgumentException>(() => CreateAccessor().GetValue("{{ Account.Name }}"));
    }

    [Fact]
    public void GetCollection_ReturnsChainedValues()
    {
        Assert.Equal(
            new[] { "Карти", "Будинок", "Автомобіль" },
            CreateAccessor().GetCollection("{{person.Name}}"));
    }

    [Fact]
    public void GetCollection_FormatsEachItem()
    {
        WithInvariantCulture(() => Assert.Equal(
            new[] { "15,600", "200,000", "45,300" },
            CreateAccessor().GetCollection("{{person.Price|N0}}")));
    }

    [Fact]
    public void GetCollection_ChainOverScalarItems()
    {
        Assert.Equal(new object[] { 5, 4 }, CreateAccessor().GetCollection("{{tags.Length}}"));
    }

    [Fact]
    public void GetCollection_ScalarRoot_ThrowsMemberAccess()
    {
        Assert.Throws<MemberAccessException>(() => CreateAccessor().GetCollection("{{Account}}"));
    }

    [Fact]
    public void GetCollection_UnknownRoot_ThrowsArgument()
    {
        Assert.Throws<ArgumentException>(() => CreateAccessor().GetCollection("{{Unknown}}"));
    }

    [Theory]
    [InlineData("{{person.Name}}", true)]
    [InlineData("{{person}}", true)]
    [InlineData("{{Account.Name}}", false)]
    [InlineData("{{Unknown.Root}}", false)]
    public void IsCollectionTemplate_ChecksRootKind(string template, bool expected)
    {
        Assert.Equal(expected, CreateAccessor().IsCollectionTemplate(template));
    }

    [Fact]
    public void GetPropertyValue_SubclassCanExtendChain()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.SingleTemplateEntities["Account"] = new AccountModel();
        var accessor = new ShoutingAccessor(descriptor);
        Assert.Equal("ІВАН", accessor.GetValue("{{Account.Shout}}"));
    }

    private static DefaultTemplateValueAccessor CreateAccessor()
    {
        var descriptor = new TemplateDescriptor();
        descriptor.SingleTemplateEntities["Account"] = new AccountModel();
        descriptor.CollectionTemplateEntities["person"] = new List<PersonModel>
        {
            new() { Name = "Карти", Price = 15600 },
            new() { Name = "Будинок", Price = 200000 },
            new() { Name = "Автомобіль", Price = 45300 }
        };
        descriptor.CollectionTemplateEntities["tags"] = new List<string> { "alpha", "beta" };
        return new DefaultTemplateValueAccessor(descriptor);
    }

    private static void WithInvariantCulture(Action action)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private sealed class ShoutingAccessor : DefaultTemplateValueAccessor
    {
        public ShoutingAccessor(TemplateDescriptor templateDescriptor) : base(templateDescriptor)
        {
        }

        protected override object GetPropertyValue(object currentMember, string propertyName)
        {
            if (propertyName == "Shout" && currentMember is AccountModel account)
            {
                return account.Name.ToUpperInvariant();
            }
            return base.GetPropertyValue(currentMember, propertyName);
        }
    }

    private sealed class AccountModel
    {
        public string Name { get; set; } = "Іван";
        public decimal Amount { get; set; } = 1234.56m;
        public CompanyModel? Company { get; set; }
    }

    private sealed class CompanyModel
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class PersonModel
    {
        public string Name { get; set; } = string.Empty;
        public int Price { get; set; }
    }
}