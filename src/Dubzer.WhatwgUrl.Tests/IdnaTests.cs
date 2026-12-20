using System.IO;
using System.Linq;
using Argon;
using Dubzer.WhatwgUrl.Tests.Models;
using Xunit;

namespace Dubzer.WhatwgUrl.Tests;

public class IdnaTests
{
    private readonly ITestOutputHelper _output;

    public IdnaTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ParseHost(Uts46TestCase testCase)
    {
        _output.WriteLine($"Input: {testCase.Input}");
        if (testCase.Comment != null)
        {
            _output.WriteLine($"Comment: {testCase.Comment}");
        }

        var result = HostParser.Parse(testCase.Input, isOpaque: false);

        if (testCase.Output == null)
        {
            Assert.False(result);
            return;
        }

        Assert.True(result);
        Assert.Equal(testCase.Output, result.Value.ToComponent(testCase.Input).GetString(testCase.Input));
    }

    public static TheoryData<Uts46TestCase> Cases() =>
        [.. JArray.Parse(File.ReadAllText("Resources/IdnaTestV2.json"))
            .Where(x => x.Type == JTokenType.Object)
            .Select(x => x.ToObject<Uts46TestCase>()!)
            .Where(x => !string.IsNullOrEmpty(x.Input))];
}
