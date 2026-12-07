using System;
using System.Windows.Markup;

namespace MiamiGraphics.Installer.Services;

[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension : MarkupExtension
{
	[ConstructorArgument("key")]
	public string Key { get; set; } = "";

	public TExtension()
	{
	}

	public TExtension(string key)
	{
		Key = key;
	}

	public override object ProvideValue(IServiceProvider serviceProvider)
	{
		return Strings.T(Key);
	}
}
