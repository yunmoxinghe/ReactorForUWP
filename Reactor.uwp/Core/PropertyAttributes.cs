using System;

namespace Microsoft.UI.Reactor;

/// <summary>
/// PropertyGrid 属性注解特性族（官方 Reactor.Wrappers.Abstractions）。
/// UWP 侧没有 PropertyGrid 消费方，补声明让调用点能编过。
/// 行为层偏离：这些特性只在反射/源码生成时有意义，运行时不生效。
/// </summary>

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class PropertyCategoryAttribute : Attribute
{
    public string Name { get; }
    public PropertyCategoryAttribute(string name) => Name = name;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class PropertyDescriptionAttribute : Attribute
{
    public string Text { get; }
    public PropertyDescriptionAttribute(string text) => Text = text;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class PropertyDisplayNameAttribute : Attribute
{
    public string Name { get; }
    public PropertyDisplayNameAttribute(string name) => Name = name;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class PropertyHiddenAttribute : Attribute
{
    public PropertyHiddenAttribute() { }
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class PropertyOrderAttribute : Attribute
{
    public int Order { get; }
    public PropertyOrderAttribute(int order) => Order = order;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class PropertyReadOnlyAttribute : Attribute
{
    public PropertyReadOnlyAttribute() { }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false)]
public sealed class ReactorSourceTransparentAttribute : Attribute
{
    public ReactorSourceTransparentAttribute() { }
}
