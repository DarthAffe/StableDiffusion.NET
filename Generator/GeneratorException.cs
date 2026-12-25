using System;

namespace StableDiffusion.NET.Generator;

public sealed class GeneratorException(string message) : Exception(message);