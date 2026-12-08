namespace SyntaxKeyboard.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new MainPage())
		{
			Title = "Syntax Keyboard Configurator",
			Width = 1280,
			Height = 860,
			MinimumWidth = 820,
			MinimumHeight = 640
		};
	}
}
