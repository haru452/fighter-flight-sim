using System;
using System.Collections.Generic;
using FlightCore.Scenarios;
using Xunit;

namespace FlightCore.UnitTests
{
    public class MiniJsonTests
    {
        [Theory]
        [InlineData("-1.5", -1.5)]
        [InlineData("2e3", 2000.0)]
        [InlineData("-1.25E-2", -0.0125)]
        [InlineData("0", 0.0)]
        public void Numbers(string text, double expected)
        {
            Assert.Equal(expected, (double)MiniJson.Parse(text));
        }

        [Fact]
        public void Strings_and_escapes()
        {
            Assert.Equal("a\"b\\c/d\n\t\u00e9", (string)MiniJson.Parse("\"a\\\"b\\\\c\\/d\\n\\t\\u00e9\""));
        }

        [Fact]
        public void Literals_arrays_objects_and_whitespace()
        {
            var o = (Dictionary<string, object>)MiniJson.Parse(" {\n \"a\" : [ true , false , null , 1 ] , \"b\" : { } , \"c\" : [ ] }\r\n");
            var a = (List<object>)o["a"];
            Assert.Equal(new object[] { true, false, null, 1.0 }, a.ToArray());
            Assert.Empty((Dictionary<string, object>)o["b"]);
            Assert.Empty((List<object>)o["c"]);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("{\"a\":1,}")]
        [InlineData("[1,]")]
        [InlineData("{\"a\":1} x")]
        [InlineData("[1 2]")]
        [InlineData("{\"a\" 1}")]
        [InlineData("\"abc")]
        [InlineData("\"\\q\"")]
        [InlineData("\"\\u12\"")]
        [InlineData("-")]
        [InlineData("1.2.3")]
        [InlineData("tru")]
        [InlineData("{a:1}")]
        public void Malformed_input_throws_FormatException(string text)
        {
            Assert.Throws<FormatException>(() => MiniJson.Parse(text));
        }

        [Fact]
        public void Null_text_throws_FormatException()
        {
            Assert.Throws<FormatException>(() => MiniJson.Parse(null));
        }
    }
}
