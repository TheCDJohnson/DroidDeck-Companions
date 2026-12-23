using System;

namespace MegaCrit.Sts2.Core.Modding;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ModInitializerAttribute : Attribute
{
    public ModInitializerAttribute(string initializerMethod) { }
}
