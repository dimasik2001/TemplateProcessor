using System.Globalization;
using TemplateProcessor.Core.Processor;
using TemplateProcessor.Core.TemplateStructureModels;
using TemplateProcessor.Excel;
using TemplateProcessor.Tests.Helpers;

namespace TemplateProcessor.Tests.Integration;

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

    [Fact]
    public void Render_MultipleTemplatesInOneCell()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{{a.Name}} + {{b}}")).Build();

        var result = Render(template, descriptor =>
        {
            descriptor.SingleTemplateEntities["a"] = new Account { Name = "Іван" };
            descriptor.SingleTemplateEntities["b"] = "Привіт";
        });

        using var book = new ResultBook(result);
        Assert.Equal("Іван + Привіт", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_ScalarAndCollectionInSameRow()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A3", "{{person.Name}}"), ("B3", "{{Account.Name}}"))
            .Build();

        var result = Render(template, descriptor =>
        {
            descriptor.SingleTemplateEntities["Account"] = new Account { Name = "Іван" };
            descriptor.CollectionTemplateEntities["person"] = People();
        });

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A3"));
        Assert.Equal("Будинок", book.Text("Report", "A4"));
        Assert.Equal("Іван", book.Text("Report", "B3"));
        Assert.Equal("Іван", book.Text("Report", "B4"));
    }

    [Fact]
    public void Render_ScalarPropertyChain()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{{Account.Company.Name}}")).Build();

        var result = Render(template, descriptor =>
        {
            descriptor.SingleTemplateEntities["Account"] = new Account
            {
                Company = new Company { Name = "Рога й копита" }
            };
        });

        using var book = new ResultBook(result);
        Assert.Equal("Рога й копита", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_CollectionPropertyChain()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A3", "{{person.Address.City}}")).Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = new List<Person>
        {
            new Person { Name = "Карти", Address = new Address { City = "Київ" } },
            new Person { Name = "Будинок", Address = new Address { City = "Львів" } }
        });

        using var book = new ResultBook(result);
        Assert.Equal("Київ", book.Text("Report", "A3"));
        Assert.Equal("Львів", book.Text("Report", "A4"));
    }

    [Fact]
    public void Render_ScalarFormat()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{{Account.Amount|N2}}")).Build();

        var result = RenderWithInvariantCulture(template, descriptor =>
        {
            descriptor.SingleTemplateEntities["Account"] = new Account { Amount = 1234.56m };
        });

        using var book = new ResultBook(result);
        Assert.Equal("1,234.56", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_CollectionFormat()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A3", "{{person.Price|N0}}")).Build();

        var result = RenderWithInvariantCulture(template, descriptor => descriptor.CollectionTemplateEntities["person"] = People());

        using var book = new ResultBook(result);
        Assert.Equal("15,600", book.Text("Report", "A3"));
        Assert.Equal("200,000", book.Text("Report", "A4"));
    }

    [Fact]
    public void Render_CollectionOfScalars()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A3", "{{tags}}")).Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["tags"] = new List<string> { "перший", "другий" });

        using var book = new ResultBook(result);
        Assert.Equal("перший", book.Text("Report", "A3"));
        Assert.Equal("другий", book.Text("Report", "A4"));
    }

    [Fact]
    public void Render_SingleItemCollection()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A3", "{{person.Name}}"), ("A5", "Підвал"))
            .Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = new List<Person>
        {
            new Person { Name = "Карти", Price = 15600 }
        });

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A3"));
        Assert.Equal("Підвал", book.Text("Report", "A5"));
    }

    [Fact]
    public void Render_EmptyCollection_KeepsRowAndClearsKey()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A3", "{{tags}}"), ("A5", "Підвал"))
            .Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["tags"] = new List<string>());

        using var book = new ResultBook(result);
        Assert.True(string.IsNullOrEmpty(book.Text("Report", "A3")));
        Assert.Equal("Підвал", book.Text("Report", "A5"));
    }

    [Fact]
    public void Render_IndexesWithoutConverter_AreZeroBased()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A3", "{{person_index}}"), ("B3", "{{person.Name}}"))
            .Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = People(), oneBasedIndexes: false);

        using var book = new ResultBook(result);
        Assert.Equal("0", book.Text("Report", "A3"));
        Assert.Equal("1", book.Text("Report", "A4"));
    }

    [Fact]
    public void Render_UnknownTemplate_StaysInCell()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{{Unknown.Root}}")).Build();

        var result = Render(template, descriptor => descriptor.SingleTemplateEntities["Account"] = new Account { Name = "Іван" });

        using var book = new ResultBook(result);
        Assert.Equal("{{Unknown.Root}}", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_NullCollectionItem_KeepsTemplate()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A3", "{{person.Name}}"), ("B3", "{{person.Price}}"))
            .Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = new List<Person>
        {
            new Person { Name = "Карти", Price = 15600 },
            new Person { Name = null!, Price = 200000 }
        });

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A3"));
        Assert.Equal("15600", book.Text("Report", "B3"));
        Assert.Equal("{{person.Name}}", book.Text("Report", "A4"));
        Assert.Equal("200000", book.Text("Report", "B4"));
    }

    [Fact]
    public void Render_MultipleSheets()
    {
        var template = new TestWorkbook()
            .AddSheet("Report", ("A1", "{{a.Name}}"))
            .AddSheet("Log", ("A1", "{{b.Name}}"))
            .Build();

        var result = Render(template, descriptor =>
        {
            descriptor.SingleTemplateEntities["a"] = new Account { Name = "Іван" };
            descriptor.SingleTemplateEntities["b"] = new Account { Name = "Олена" };
        });

        using var book = new ResultBook(result);
        Assert.Equal("Іван", book.Text("Report", "A1"));
        Assert.Equal("Олена", book.Text("Log", "A1"));
    }

    [Fact]
    public void Render_MultipleCollectionRows()
    {
        var template = new TestWorkbook()
            .AddSheet("Report",
                ("A3", "{{person.Name}}"),
                ("B3", "{{person.Price}}"),
                ("A6", "{{tag.Name}}"),
                ("A9", "Підвал"))
            .Build();

        var result = Render(template, descriptor =>
        {
            descriptor.CollectionTemplateEntities["person"] = People();
            descriptor.CollectionTemplateEntities["tag"] = new List<Tag> { new Tag { Name = "перший" } };
        });

        using var book = new ResultBook(result);
        Assert.Equal("Карти", book.Text("Report", "A3"));
        Assert.Equal("15600", book.Text("Report", "B3"));
        Assert.Equal("Будинок", book.Text("Report", "A4"));
        Assert.Equal("200000", book.Text("Report", "B4"));
        Assert.Equal("перший", book.Text("Report", "A7"));
        Assert.Equal("Підвал", book.Text("Report", "A10"));
    }

    [Fact]
    public void Render_PreservesSurroundingText()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A3", "Ціна: {{person.Price}} грн")).Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = People());

        using var book = new ResultBook(result);
        Assert.Equal("Ціна: 15600 грн", book.Text("Report", "A3"));
        Assert.Equal("Ціна: 200000 грн", book.Text("Report", "A4"));
    }

    [Fact]
    public void Render_TemplateWithSpaces_StaysInCell()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "{{ person.Name }}")).Build();

        var result = Render(template, descriptor => descriptor.CollectionTemplateEntities["person"] = People());

        using var book = new ResultBook(result);
        Assert.Equal("{{ person.Name }}", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_InlineStringCells_AreIgnored()
    {
        var template = new TestWorkbook().AddSheetInline("Report", ("A1", "{{Account.Name}}")).Build();

        var result = Render(template, descriptor => descriptor.SingleTemplateEntities["Account"] = new Account { Name = "Іван" });

        using var book = new ResultBook(result);
        Assert.Equal("{{Account.Name}}", book.Text("Report", "A1"));
    }

    [Fact]
    public void Render_PathAndOutput_WritesFile()
    {
        var template = new TestWorkbook().AddSheet("Report", ("A1", "Ім'я: {{Account.Name}}")).Build();
        var directory = Path.Combine(Path.GetTempPath(), "TemplateProcessorTests");
        Directory.CreateDirectory(directory);
        var templatePath = Path.Combine(directory, $"template-{Guid.NewGuid():N}.xlsx");
        var outputPath = Path.Combine(directory, $"output-{Guid.NewGuid():N}.xlsx");
        File.WriteAllBytes(templatePath, template);
        try
        {
            var descriptor = new TemplateDescriptor();
            descriptor.SingleTemplateEntities["Account"] = new Account { Name = "Іван" };
            var accessor = new DefaultTemplateValueAccessor(descriptor);
            new OpenXmlExcelTemplateEngine(accessor, accessor.TemplateValidator).Render(templatePath, outputPath);

            using var book = new ResultBook(File.ReadAllBytes(outputPath));
            Assert.Equal("Ім'я: Іван", book.Text("Report", "A1"));
        }
        finally
        {
            File.Delete(templatePath);
            File.Delete(outputPath);
        }
    }

    private static byte[] Render(byte[] template, Action<TemplateDescriptor> describe, bool oneBasedIndexes = true)
    {
        var descriptor = new TemplateDescriptor();
        describe(descriptor);
        descriptor.AddIndexesForAllCollections(oneBasedIndexes ? index => index + 1 : null);

        var accessor = new DefaultTemplateValueAccessor(descriptor);
        var engine = new OpenXmlExcelTemplateEngine(accessor, accessor.TemplateValidator);

        using var stream = new MemoryStream();
        stream.Write(template, 0, template.Length);
        stream.Position = 0;
        engine.Render(stream);
        return stream.ToArray();
    }

    private static byte[] RenderWithInvariantCulture(byte[] template, Action<TemplateDescriptor> describe, bool oneBasedIndexes = true)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            return Render(template, describe, oneBasedIndexes);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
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
        public Address? Address { get; set; }
    }

    private sealed class Address
    {
        public string City { get; set; } = string.Empty;
    }

    private sealed class Account
    {
        public string Name { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public Company? Company { get; set; }
    }

    private sealed class Company
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class Tag
    {
        public string Name { get; set; } = string.Empty;
    }
}