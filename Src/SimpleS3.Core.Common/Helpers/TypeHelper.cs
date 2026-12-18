using System.Reflection;
using Genbox.SimpleS3.Core.Common.Validation;

namespace Genbox.SimpleS3.Core.Common.Helpers;

/// <summary>Provides the <c>TypeHelper</c> API.</summary>
public static class TypeHelper
{
    /// <summary>Provides the <c>GetInstanceTypesInheritedFrom&lt;T&gt;</c> API.</summary>
    public static IEnumerable<Type> GetInstanceTypesInheritedFrom<T>(Assembly? assembly = null) => GetInstanceTypesInheritedFrom(typeof(T), assembly);

    /// <summary>Provides the <c>GetInstanceTypesInheritedFrom</c> API.</summary>
    public static IEnumerable<Type> GetInstanceTypesInheritedFrom(Type type, Assembly? assembly = null)
    {
        Validator.RequireNotNull(type);

        return GetInstanceTypesInheritedFromIterator(type, assembly ?? type.Assembly);
    }

    /// <summary>Provides the <c>GetTypesInheritedFrom</c> API.</summary>
    public static IEnumerable<Type> GetTypesInheritedFrom(Type type, Assembly? assembly = null)
    {
        Validator.RequireNotNull(type);

        return GetTypesInheritedFromIterator(type, assembly ?? type.Assembly);
    }

    private static IEnumerable<Type> GetInstanceTypesInheritedFromIterator(Type type, Assembly assembly)
    {
        foreach (Type exportedType in GetTypesInheritedFromIterator(type, assembly))
        {
            if (!exportedType.IsClass)
                continue;

            if (exportedType.IsAbstract)
                continue;

            if (exportedType.IsInterface)
                continue;

            yield return exportedType;
        }
    }

    private static IEnumerable<Type> GetTypesInheritedFromIterator(Type type, Assembly assembly)
    {
        foreach (Type exportedType in assembly.GetTypes())
        {
            //Skip the type itself - we only want types that inherit from the type
            if (exportedType == type)
                continue;

            if (type.IsAssignableFrom(exportedType))
                yield return exportedType;
            else if (type.IsAssignableFromGeneric(exportedType))
                yield return exportedType;
        }
    }

    private static bool IsAssignableFromGeneric(this Type type, Type exportedType)
    {
        if (exportedType.IsGenericType && exportedType.GetGenericTypeDefinition() == type)
            return true;

        Type[] interfaceTypes = exportedType.GetInterfaces();

        foreach (Type ifaceType in interfaceTypes)
        {
            if (ifaceType.IsGenericType && ifaceType.GetGenericTypeDefinition() == type)
                return true;
        }

        return false;
    }
}