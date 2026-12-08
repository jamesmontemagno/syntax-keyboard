using Foundation;
using UIKit;

namespace SyntaxKeyboard.App;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	// Multiple scenes are only on so closing the window doesn't quit; one window is enough, so drop File > New Window.
	public override void BuildMenu(IUIMenuBuilder builder)
	{
		base.BuildMenu(builder);
		if (builder.System != UIMenuSystem.MainSystem) return;
		var newWindow = OperatingSystem.IsMacCatalystVersionAtLeast(26) ? UIMenuIdentifier.NewItem.GetConstant() : UIMenuIdentifier.NewScene.GetConstant();
		if (newWindow is not null) builder.RemoveMenu(newWindow);
	}
}
