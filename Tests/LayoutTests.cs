using System;
using System.Reflection;
using System.Runtime.InteropServices;
using StableDiffusion.NET.Generator;
using Xunit;

namespace StableDiffusion.NET.Tests;

public class LayoutTests
{
    [Fact]
    public void StructsMatchTheHeader()
    {
        Assert.NotEmpty(Repository.Upstream.Api.Structs);

        foreach (NativeStruct type in Repository.Upstream.Api.Structs)
            CheckStruct(typeof(Native.Types), type);
    }

    private static void CheckStruct(Type container, NativeStruct expected)
    {
        Type? type = container.GetNestedType(expected.Name, BindingFlags.Public | BindingFlags.NonPublic);
        Assert.True(type != null, $"{expected.Name} is missing");

        int size = Marshal.SizeOf(type);
        Assert.True(expected.Size == size, $"{expected.Name}: expected {expected.Size} bytes but was {size}");

        FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
        Assert.Equal(expected.Fields.Count, fields.Length);

        for (int i = 0; i < fields.Length; i++)
        {
            Assert.Equal(expected.Fields[i].Name, fields[i].Name);
            Assert.Equal(expected.Fields[i].Offset, (long)Marshal.OffsetOf(type, fields[i].Name));
        }

        foreach (NativeStruct nestedType in expected.NestedTypes)
            CheckStruct(type, nestedType);
    }
}