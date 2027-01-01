using Microsoft.Extensions.DependencyInjection;

namespace MauiAppQiangShouQi
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());
#if WINDOWS
            window.Width = 1280;
            window.Height = 720;
#endif
            return window;
        }
    }
}