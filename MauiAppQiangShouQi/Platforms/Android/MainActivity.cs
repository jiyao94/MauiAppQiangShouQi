using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using MauiAppQiangShouQi.Services;

namespace MauiAppQiangShouQi
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ScreenOrientation = ScreenOrientation.Landscape, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    [IntentFilter(new[] { "android.intent.action.MAIN" }, Categories = new[] { "android.intent.category.LEANBACK_LAUNCHER" })]
    public class MainActivity : MauiAppCompatActivity
    {
        private bool backHandledOnDown;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            MainPage.IsTvDevice = PackageManager?.HasSystemFeature("android.software.leanback") == true;
            base.OnCreate(savedInstanceState);
        }

        protected override void OnPause()
        {
            MainPage.Current?.SaveForBackground();
            GameAudio.PauseForBackground();
            base.OnPause();
        }

        protected override void OnResume()
        {
            base.OnResume();
            GameAudio.ResumeForBackground();
        }

        public override bool DispatchKeyEvent(KeyEvent? e)
        {
            if (e != null && MainPage.Current is { } page)
            {
                var key = MapRemoteKey(e.KeyCode);
                if (key != RemoteKey.None)
                {
                    if (e.Action == KeyEventActions.Down && e.RepeatCount == 0)
                    {
                        var handled = page.HandleRemoteKey(key);
                        if (key == RemoteKey.Back)
                            backHandledOnDown = handled;
                        if (handled)
                            return true;
                    }
                    else if (e.Action == KeyEventActions.Down && key != RemoteKey.Back)
                    {
                        return true;
                    }
                    else if (e.Action == KeyEventActions.Up)
                    {
                        if (key == RemoteKey.Back)
                        {
                            if (backHandledOnDown)
                            {
                                backHandledOnDown = false;
                                return true;
                            }
                        }
                        else
                        {
                            return true;
                        }
                    }
                }
            }
            return base.DispatchKeyEvent(e);
        }

        private static RemoteKey MapRemoteKey(Keycode keyCode) => keyCode switch
        {
            Keycode.DpadUp => RemoteKey.Up,
            Keycode.DpadDown => RemoteKey.Down,
            Keycode.DpadLeft => RemoteKey.Left,
            Keycode.DpadRight => RemoteKey.Right,
            Keycode.DpadCenter or Keycode.Enter or Keycode.NumpadEnter or Keycode.ButtonA => RemoteKey.Select,
            Keycode.Back => RemoteKey.Back,
            _ => RemoteKey.None
        };
    }
}
