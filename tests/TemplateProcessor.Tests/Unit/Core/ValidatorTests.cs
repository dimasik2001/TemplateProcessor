using TemplateProcessor.Core.Validators;

namespace TemplateProcessor.Tests.Unit.Core;

public class ValidatorTests
{
    private readonly DefaultTemplateValidator _validator = new();

    [Theory]
    [InlineData("{{Account}}", true)]
    [InlineData("{{Account.Name}}", true)]
    [InlineData("{{ x }}", true)]
    [InlineData("{{Account.Amount|N2}}", true)]
    [InlineData("{{_private.Value}}", true)]
    [InlineData("{{a.b.c}}", true)]
    [InlineData("{{}}", false)]
    [InlineData("{Account}", false)]
    [InlineData("{{Account}", false)]
    [InlineData("Account}}", false)]
    [InlineData("{{Account.Name} }", false)]
    [InlineData("", false)]
    public void IsTemplate_ChecksBracesAndLength(string template, bool expected)
    {
        Assert.Equal(expected, _validator.IsTemplate(template));
    }

    [Fact]
    public void HasTemplates_FindsSingleTemplate()
    {
        Assert.True(_validator.HasTemplates("Ім'я: {{Account.Name}}", out var templates));
        Assert.Equal(new[] { "{{Account.Name}}" }, templates);
    }

    [Fact]
    public void HasTemplates_FindsSeveralTemplates()
    {
        Assert.True(_validator.HasTemplates("{{a.Name}} та {{b}}", out var templates));
        Assert.Equal(new[] { "{{a.Name}}", "{{b}}" }, templates);
    }

    [Fact]
    public void HasTemplates_FindsTemplateWithFormat()
    {
        Assert.True(_validator.HasTemplates("{{Account.Amount|N2}}", out var templates));
        Assert.Equal(new[] { "{{Account.Amount|N2}}" }, templates);
    }

    [Fact]
    public void HasTemplates_FindsTemplateWithSpaces()
    {
        Assert.True(_validator.HasTemplates("{{ Account.Name }}", out var templates));
        Assert.Equal(new[] { "{{ Account.Name }}" }, templates);
    }

    [Theory]
    [InlineData("")]
    [InlineData("звичайний текст")]
    [InlineData("{{123}}")]
    [InlineData("{{a b}}")]
    [InlineData("{Account}")]
    public void HasTemplates_ReturnsFalseWithoutValidTemplates(string text)
    {
        Assert.False(_validator.HasTemplates(text, out var templates));
        Assert.Empty(templates);
    }
}