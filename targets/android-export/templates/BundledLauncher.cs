using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;
namespace Confectory.Android;

// Only this Activity is exported. Incoming intents cannot select a project.
[Activity(MainLauncher=true, Exported=true)]
public sealed class BundledLauncher : Activity
{
    bool opening;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        var list = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var scroll = new ScrollView(this);
        scroll.AddView(list);
        list.AddView(new TextView(this) { Text = "프로젝트 선택", TextSize = 22, Gravity = global::Android.Views.GravityFlags.Center });
        for (int i = 0; i < BundledProjects.Count; i++)
        {
            int slot = i;
            var project = BundledProjects.Get(slot);
            var button = new Button(this) { Text = $"{project.Id}  ·  r{project.Revision}\n{project.Entry}" };
            button.SetAllCaps(false);
            button.Click += (_, _) =>
            {
                if (opening) return;
                opening = true;
                StartActivity(new Intent(this, BundledProjects.Activity(slot)));
            };
            list.AddView(button);
        }
        SetContentView(scroll);
    }

    protected override void OnResume()
    {
        base.OnResume();
        opening = false;
    }
}
