using System.Linq;
using Robust.Client.UserInterface;

namespace Content.Client.Stylesheets;

public abstract partial class BaseStylesheet
{
    public StyleRule[] GetSheetletRules<TSheetTy>(Type sheetletTy, StylesheetManager man)
    {
        Sheetlet<TSheetTy>? sheetlet = null;
        try
        {
            if (sheetletTy.ContainsGenericParameters)
            {
                if (SandboxHelper.CreateInstance(sheetletTy.MakeGenericType(typeof(TSheetTy))) is Sheetlet<TSheetTy>
                    sheetlet1)
                    sheetlet = sheetlet1;
            }
            else if (SandboxHelper.CreateInstance(sheetletTy) is Sheetlet<TSheetTy> sheetlet2)
            {
                sheetlet = sheetlet2;
            }
        }
        // thrown when `sheetletTy.MakeGenericType` is given a type that does not satisfy the type constraints of
        // `sheetletTy`
        catch (ArgumentException) { }

        if (sheetlet is not null)
        {
            man.UnusedSheetlets.Remove(sheetletTy);
            return sheetlet.GetRules((TSheetTy)(object)this, _config);
        }
        else
            return [];
    }

    public StyleRule[] GetAllSheetletRules<TSheetTy, TAttrib>(StylesheetManager man)
        where TAttrib : Attribute
    {
        var tys = OrderSheetlets(ReflectionManager.FindTypesWithAttribute<TAttrib>()); // GraveShift
        var rules = new List<StyleRule>();

        foreach (var ty in tys)
        {
            rules.AddRange(GetSheetletRules<TSheetTy>(ty, man));
        }

        return rules.ToArray();
    }

    /// <summary>
    /// GraveShift - of two rules that are equally specific the later one wins, and reflection gives the types in another
    /// order at each start. The general sheetlets come first, so that those of a single window win over them.
    /// </summary>
    public static IEnumerable<Type> OrderSheetlets(IEnumerable<Type> sheetlets)
    {
        return sheetlets
            .OrderBy(type => type.Namespace?.StartsWith("Content.Client.Stylesheets", StringComparison.Ordinal) != true)
            .ThenBy(type => type.FullName, StringComparer.Ordinal);
    }
}
