using System.Collections.Generic;
using LayoutFix.Core.Models;
using LayoutFix.Core.Services;
using Xunit;

namespace LayoutFix.Tests;

public class LayoutConverterTests
{
    private readonly Layout _en;
    private readonly Layout _ru;

    [Theory]
    [InlineData(";]", "en-US", "жъ")]
    [InlineData(";]", "unknown", null)]
    [InlineData("12", "en-US", null)]
    [InlineData(";a", "en-US", null)]
    public void ExplicitPunctuationRequiresKnownSourceAndRoundTrip(string input, string current, string? expected)
    {
        Assert.Equal(expected, LayoutConverter.ConvertExplicitPunctuation(
            new LayoutConverter(), input, new[] { _en, _ru }, current).Text);
    }

    public LayoutConverterTests()
    {
        _en = new Layout { 
            Code = "en-US", 
            Keys = new Dictionary<string, string> { {"q","q"},{"w","w"},{"e","e"},{"r","r"},{"t","t"},{"y","y"},{"u","u"},{"i","i"},{"o","o"},{"p","p"},{"[","["},{"]","]"},{"a","a"},{"s","s"},{"d","d"},{"f","f"},{"g","g"},{"h","h"},{"j","j"},{"k","k"},{"l","l"},{";",";"},{"'","'"},{"z","z"},{"x","x"},{"c","c"},{"v","v"},{"b","b"},{"n","n"},{"m","m"},{",",","},{".","."},{"`","`"},{"/","/"},{"\\","\\"} }, 
            ShiftKeys = new Dictionary<string, string>{ {"q","Q"},{"w","W"},{"e","E"},{"r","R"},{"t","T"},{"y","Y"},{"u","U"},{"i","I"},{"o","O"},{"p","P"},{"[","{"},{"]","}"},{"a","A"},{"s","S"},{"d","D"},{"f","F"},{"g","G"},{"h","H"},{"j","J"},{"k","K"},{"l","L"},{";",":"},{"'","\""},{"z","Z"},{"x","X"},{"c","C"},{"v","V"},{"b","B"},{"n","N"},{"m","M"},{",","<"},{".",">"},{"`","~"},{"/","?"},{"\\","|"},{"1","!"},{"2","@"},{"3","#"},{"4","$"},{"5","%"},{"6","^"},{"7","&"},{"8","*"},{"9","("},{"0",")"},{"-","_"},{"=","+"} }
        };
        _ru = new Layout { 
            Code = "ru-RU", 
            Keys = new Dictionary<string, string> { {"q","й"},{"w","ц"},{"e","у"},{"r","к"},{"t","е"},{"y","н"},{"u","г"},{"i","ш"},{"o","щ"},{"p","з"},{"[","х"},{"]","ъ"},{"a","ф"},{"s","ы"},{"d","в"},{"f","а"},{"g","п"},{"h","р"},{"j","о"},{"k","л"},{"l","д"},{";","ж"},{"'","э"},{"z","я"},{"x","ч"},{"c","с"},{"v","м"},{"b","и"},{"n","т"},{"m","ь"},{",","б"},{".","ю"},{"`","ё"},{"/","."},{"\\","\\"} }, 
            ShiftKeys = new Dictionary<string, string>{ {"1","!"},{"2","\""},{"3","№"},{"4",";"},{"5","%"},{"6",":"},{"7","?"},{"8","*"},{"9","("},{"0",")"},{"-","_"},{"=","+"},{"`","Ё"},{"q","Й"},{"w","Ц"},{"e","У"},{"r","К"},{"t","Е"},{"y","Н"},{"u","Г"},{"i","Ш"},{"o","Щ"},{"p","З"},{"[","Х"},{"]","Ъ"},{"a","Ф"},{"s","Ы"},{"d","В"},{"f","А"},{"g","П"},{"h","Р"},{"j","О"},{"k","Л"},{"l","Д"},{";","Ж"},{"'","Э"},{"z","Я"},{"x","Ч"},{"c","С"},{"v","М"},{"b","И"},{"n","Т"},{"m","Ь"},{",","Б"},{".","Ю"},{"/",","} }
        };
    }

    [Fact]
    public void ConvertTo_Ru_To_En()
    {
        var converter = new LayoutConverter();
        var result = converter.ConvertTo("руддщ", _en, _ru);
        Assert.Equal("hello", result);
    }

    [Fact]
    public void ConvertTo_En_To_Ru()
    {
        var converter = new LayoutConverter();
        var result = converter.ConvertTo("ghbdtn", _ru, _en);
        Assert.Equal("привет", result);
    }

    [Fact]
    public void ConvertTo_En_To_Ru_Preserves_Case()
    {
        var converter = new LayoutConverter();
        var result = converter.ConvertTo("Ghbdtn", _ru, _en);
        Assert.Equal("Привет", result);
    }

    [Fact]
    public void ConvertTo_DuplicateUnshiftedSourceOutput_DoesNotGuessOrThrow()
    {
        var source = new Layout
        {
            Code = "custom-source",
            Keys = new Dictionary<string, string>
            {
                ["a"] = "x",
                ["b"] = "x",
                ["c"] = "y"
            }
        };
        var target = new Layout
        {
            Code = "custom-target",
            Keys = new Dictionary<string, string>
            {
                ["a"] = "α",
                ["b"] = "β",
                ["c"] = "γ"
            }
        };

        var result = new LayoutConverter().ConvertTo("xy", target, source);

        Assert.Equal("xγ", result);
    }

    [Fact]
    public void ConvertTo_DuplicateShiftedSourceOutput_DoesNotGuessOrThrow()
    {
        var source = new Layout
        {
            Code = "custom-source",
            ShiftKeys = new Dictionary<string, string>
            {
                ["a"] = "X",
                ["b"] = "X",
                ["c"] = "Y"
            }
        };
        var target = new Layout
        {
            Code = "custom-target",
            ShiftKeys = new Dictionary<string, string>
            {
                ["a"] = "Α",
                ["b"] = "Β",
                ["c"] = "Γ"
            }
        };

        var result = new LayoutConverter().ConvertTo("XY", target, source);

        Assert.Equal("XΓ", result);
    }
}
