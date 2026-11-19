namespace System.Diagnostics.CodeAnalysis;

// This can be dropped when we drop netstandard2.0
[AttributeUsage(AttributeTargets.Constructor, AllowMultiple = false, Inherited = false)]
internal sealed class SetsRequiredMembersAttribute : Attribute
{
}
