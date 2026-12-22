using EspansoCmdPal.Core.Models;
using EspansoCmdPal.Core.Storage;
using Xunit;

namespace EspansoCmdPal.Core.Tests;

public sealed class MatchYamlSerializerTests
{
    private readonly MatchYamlSerializer _serializer = new();

    private static string ReadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "match", "base.yml");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Deserialize_ParsesFixtureMatchesAndExtraProperties()
    {
        var yaml = ReadFixture();

        var file = _serializer.Deserialize(yaml);

        Assert.True(file.ExtraProperties.ContainsKey("imports"));
        Assert.True(file.ExtraProperties.ContainsKey("global_vars"));
        Assert.Equal(7, file.Matches.Count);

        var greeting = file.Matches[0];
        Assert.Equal(":espanso", greeting.Trigger);
        Assert.Equal("Hi there from Espanso!", greeting.Replace);
        Assert.Equal("Greeting", greeting.Label);
        Assert.Equal(new[] { "hello", "greeting" }, greeting.SearchTerms);

        var wordMatch = file.Matches[1];
        Assert.Equal("teh", wordMatch.Trigger);
        Assert.True(wordMatch.Word);
        Assert.True(wordMatch.PropagateCase);

        var multiTrigger = file.Matches[2];
        Assert.Equal(new[] { ":addr", ":address" }, multiTrigger.Triggers);
        Assert.Equal(new[] { ":addr", ":address" }, multiTrigger.GetAllTriggers());
        Assert.Contains("123 Main Street\nSpringfield, IL 62701", multiTrigger.Replace);

        var dateMatch = file.Matches[3];
        Assert.True(dateMatch.ExtraProperties.ContainsKey("vars"));

        var regexMatch = file.Matches[4];
        Assert.Equal(@":greet\((?P<name>.*)\)", regexMatch.Regex);

        var formMatch = file.Matches[5];
        Assert.True(formMatch.ExtraProperties.ContainsKey("form"));
        Assert.Equal("clipboard", formMatch.ExtraProperties["force_mode"]);
        Assert.True(formMatch.ExtraProperties.ContainsKey("form_fields"));

        var boolStrMatch = file.Matches[6];
        Assert.Equal("true", boolStrMatch.Replace);
    }

    [Fact]
    public void RoundTrip_PreservesMatchesExtraPropertiesAndStringTypes()
    {
        var original = _serializer.Deserialize(ReadFixture());
        var serialized = _serializer.Serialize(original);

        Assert.DoesNotContain("\n...\n", serialized);
        Assert.False(serialized.TrimEnd().EndsWith("...", StringComparison.Ordinal));

        var roundTripped = _serializer.Deserialize(serialized);

        Assert.Equal(original.Matches.Count, roundTripped.Matches.Count);
        Assert.True(roundTripped.ExtraProperties.ContainsKey("imports"));
        Assert.True(roundTripped.ExtraProperties.ContainsKey("global_vars"));

        Assert.Equal(":espanso", roundTripped.Matches[0].Trigger);
        Assert.Equal("Hi there from Espanso!", roundTripped.Matches[0].Replace);
        Assert.Equal(new[] { "hello", "greeting" }, roundTripped.Matches[0].SearchTerms);
        Assert.True(roundTripped.Matches[1].Word);
        Assert.True(roundTripped.Matches[1].PropagateCase);
        Assert.Equal(new[] { ":addr", ":address" }, roundTripped.Matches[2].Triggers);
        Assert.Equal(original.Matches[2].Replace, roundTripped.Matches[2].Replace);
        Assert.True(roundTripped.Matches[3].ExtraProperties.ContainsKey("vars"));
        Assert.Equal(@":greet\((?P<name>.*)\)", roundTripped.Matches[4].Regex);
        Assert.Equal("clipboard", roundTripped.Matches[5].ExtraProperties["force_mode"]);
        Assert.Equal("true", roundTripped.Matches[6].Replace);
    }

    [Fact]
    public void RoundTrip_QuotesNumericAndNullLikeStrings()
    {
        var file = new EspansoMatchFile
        {
            Matches =
            [
                new EspansoMatch
                {
                    Trigger = ":num",
                    Replace = "42",
                    ExtraProperties = new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["custom_str"] = "null",
                        ["custom_bool"] = true,
                        ["custom_int"] = 7L
                    }
                }
            ]
        };

        var yaml = _serializer.Serialize(file);
        var reparsed = _serializer.Deserialize(yaml);

        Assert.Single(reparsed.Matches);
        Assert.Equal("42", reparsed.Matches[0].Replace);
        Assert.IsType<string>(reparsed.Matches[0].ExtraProperties["custom_str"]);
        Assert.Equal("null", reparsed.Matches[0].ExtraProperties["custom_str"]);
        Assert.True(Assert.IsType<bool>(reparsed.Matches[0].ExtraProperties["custom_bool"]));
        Assert.Equal(7L, Assert.IsType<long>(reparsed.Matches[0].ExtraProperties["custom_int"]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\t  ")]
    [InlineData("# comment only\n")]
    public void Deserialize_ReturnsEmptyFileForEmptyOrCommentOnlyYaml(string input)
    {
        var file = _serializer.Deserialize(input);

        Assert.Empty(file.Matches);
        Assert.Empty(file.ExtraProperties);
    }

    [Theory]
    [InlineData("- item1\n- item2\n")]
    [InlineData("matches: not-a-sequence\n")]
    [InlineData("matches:\n  - [invalid\n")]
    public void Deserialize_ThrowsInvalidDataExceptionForInvalidYaml(string input)
    {
        Assert.Throws<InvalidDataException>(() => _serializer.Deserialize(input));
    }
}
