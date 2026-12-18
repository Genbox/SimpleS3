using System.Globalization;
using Genbox.SimpleS3.Core.Abstracts.Region;
using Genbox.SimpleS3.Core.Common.Validation;

namespace Genbox.SimpleS3.Core.Common.Extensions;

/// <summary>Provides the <c>RegionConverterExtensions</c> API.</summary>
public static class RegionConverterExtensions
{
    /// <summary>Provides the <c>GetRegion</c> API.</summary>
    public static IRegionInfo GetRegion(this IRegionConverter converter, Enum enumValue)
    {
        Validator.RequireNotNull(converter);

        int intVal = (int)Convert.ChangeType(enumValue, typeof(int), NumberFormatInfo.InvariantInfo);
        return converter.GetRegion(intVal);
    }
}