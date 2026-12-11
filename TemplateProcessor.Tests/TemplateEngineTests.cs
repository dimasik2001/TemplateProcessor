using TemplateProcessor.Core.Processor;
using TemplateProcessor.Core.TemplateStructureModels;
using TemplateProcessor.Excel;

namespace TemplateProcessor.Tests;

public class TemplateEngineTests
{
    [Fact]
    public void Render_ReplacesScalarTemplates()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "Ім'я: {{Account.Name}}"))
            .Build();

        var result = Render(template, descriptor => descriptor.SingleTemplateEntities["Account"] = new { Name = "Іван" });

        using var book = new ResultBook(result);
        Assert.Equal("Ім'я: Іван", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_ExpandsCollectionRows()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A3", "{{person.Name}}"),
                ("B3", "{{person.Price}}"),
                ("A5", "Підвал"))
            .Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = People());

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A3"));
        Assert.Equal("15600", book.Text("Report", "B3"));
        Assert.Equal("Будинок", book.Text("Report", "A4"));
        Assert.Equal("200000", book.Text("Report", "B4"));
        Assert.Equal("Підвал", book.Text("Report", "A6"));
    }

    [Fact]
    public void Render_SupportsCollectionIndexes()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A3", "{{person_index}}"),
                ("B3", "{{person.Name}}"))
            .Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = People());

        using var book = new ResultBook(result);
        Assert.Equal("1", book.Text("Report", "A3"));
        Assert.Equal("2", book.Text("Report", "A4"));
        Assert.Equal("Карти", book.Text("Report", "B3"));
        Assert.Equal("Будинок", book.Text("Report", "B4"));
    }

    [Fact]
    public void Render_CollectionRowsOfDifferentLength_FillsMissingWithEmpty()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A3", "{{person.Name}}"),
                ("B3", "{{tag.Name}}"))
            .Build();

        var result = Render(template, descriptor =>
        {
            descriptor.CollectionTemplateEntities["person"] = new List<Person>
            {
                new Person { Name = "Карти", Price = 15600 },
                new Person { Name = "Будинок", Price = 200000 },
                new Person { Name = "Автомобіль", Price = 45300 }
            };
            descriptor.CollectionTemplateEntities["tag"] = new List<Tag> { new Tag { Name = "перший" } };
        });

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A3"));
        Assert.Equal("перший", book.Text("Report", "B3"));
        Assert.Equal("Будинок", book.Text("Report", "A4"));
        Assert.True(string.IsNullOrEmpty(book.Text("Report", "B4")));
        Assert.Equal("Автомобіль", book.Text("Report", "A5"));
        Assert.True(string.IsNullOrEmpty(book.Text("Report", "B5")));
    }

    private static byte[] Render(byte[] template, Action<TemplateDescriptor> describe)
    {
        var descriptor = new TemplateDescriptor();
        describe(descriptor);
        descriptor.AddIndexesForAllCollections(index => index + 1);

        var accessor = new DefaultTemplateValueAccessor(descriptor);
        var engine = new OpenXmlExcelTemplateEngine(accessor, accessor.TemplateValidator);

        using var stream = new MemoryStream();
        stream.Write(template, 0, template.Length);
        stream.Position = 0;
        engine.Render(stream);
        return stream.ToArray();
    }

    private static List<Person> People()
    {
        return new List<Person>
        {
            new Person { Name = "Карти", Price = 15600 },
            new Person { Name = "Будинок", Price = 200000 }
        };
    }

    private sealed class Person
    {
        public string Name { get; set; } = string.Empty;
        public int Price { get; set; }
    }

    private sealed class Tag
    {
        public string Name { get; set; } = string.Empty;
    }
}