using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace SshTabManager;

/// <summary>The XAML extension "local:T": a text that follows the chosen language.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        Binding(key).ProvideValue(serviceProvider);

    public static Binding Binding(string key) => new($"[{key}]") { Source = Loc.Current, Mode = BindingMode.OneWay };
}
