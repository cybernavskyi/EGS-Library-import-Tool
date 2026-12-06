using System.Text;
using EgsLibraryImporter.Core.Eosh;

namespace EgsLibraryImporter.Core.Tests;

public sealed class MancpnSerializerTests
{
    private const string Expected =
        "{\r\n\t\"FormatVersion\": 0,\r\n\t\"CatalogNamespace\": \"11111111111111111111111111111111\",\r\n\t\"CatalogItemId\": \"22222222222222222222222222222222\",\r\n\t\"AppName\": \"33333333333333333333333333333333\"\r\n}";

    [Fact]
    public void Serialize_MatchesEgsFormatByteForByte()
    {
        var bytes = MancpnSerializer.Serialize(
            "11111111111111111111111111111111",
            "22222222222222222222222222222222",
            "33333333333333333333333333333333");

        Assert.Equal(Encoding.ASCII.GetBytes(Expected), bytes);
        Assert.Equal((byte)'{', bytes[0]);
        Assert.Equal((byte)'}', bytes[^1]);
        Assert.All(bytes, b => Assert.True(b < 0x80));
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                Assert.Equal((byte)'\r', bytes[i - 1]);
            }
        }

        Assert.Equal(4, bytes.Count(b => b == (byte)'\t'));
    }

    [Fact]
    public void Serialize_FromData_UsesSameFormat()
    {
        var bytes = MancpnSerializer.Serialize(new MancpnData(
            "11111111111111111111111111111111",
            "22222222222222222222222222222222",
            "33333333333333333333333333333333"));

        Assert.Equal(Expected, Encoding.ASCII.GetString(bytes));
    }

    [Fact]
    public void Parse_OwnOutput_RoundTrips()
    {
        var data = MancpnSerializer.Parse(Encoding.ASCII.GetBytes(Expected));

        Assert.Equal(new MancpnData("11111111111111111111111111111111", "22222222222222222222222222222222", "33333333333333333333333333333333", 0), data);
        Assert.True(data.IsComplete);
    }

    [Theory]
    [InlineData("{\n  \"AppName\": \"app\",\n  \"CatalogItemId\": \"item\",\n  \"CatalogNamespace\": \"ns\",\n  \"FormatVersion\": 0\n}\n")]
    [InlineData("{\"catalognamespace\":\"ns\",\"catalogitemid\":\"item\",\"appname\":\"app\"}")]
    [InlineData("﻿{ \"FormatVersion\" : 0 , \"CatalogNamespace\" : \"ns\" , \"CatalogItemId\" : \"item\" , \"AppName\" : \"app\" , \"Extra\": [1] }")]
    public void Parse_IsTolerantToLayout(string text)
    {
        var data = MancpnSerializer.Parse(new UTF8Encoding(false).GetBytes(text));

        Assert.Equal("ns", data.CatalogNamespace);
        Assert.Equal("item", data.CatalogItemId);
        Assert.Equal("app", data.AppName);
    }

    [Fact]
    public void Parse_MissingField_IsTypedError()
    {
        var ex = Assert.Throws<EoshFormatException>(() =>
            MancpnSerializer.Parse(Encoding.ASCII.GetBytes("{\"CatalogNamespace\":\"ns\",\"AppName\":\"app\"}")));

        Assert.Equal(EoshErrorKind.InvalidStructure, ex.Kind);
    }

    [Fact]
    public void Parse_InvalidJson_IsTypedError()
    {
        var ex = Assert.Throws<EoshFormatException>(() => MancpnSerializer.Parse(Encoding.ASCII.GetBytes("{\"Catalog")));

        Assert.Equal(EoshErrorKind.InvalidJson, ex.Kind);
    }

    [Theory]
    [InlineData("Игра")]
    [InlineData("tab\there")]
    public void Serialize_NonPrintableAscii_IsRejected(string appName)
    {
        Assert.Throws<ArgumentException>(() => MancpnSerializer.Serialize("ns", "item", appName));
    }
}
