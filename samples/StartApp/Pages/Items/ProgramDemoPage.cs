using Base.Core;
using Base.Service;
using Base.Web;
using Base.Web.Pages;
using Base.Ui;

namespace StartApp.Items;

/// <summary>
/// A made-up program for the desk demo (<c>--desk-demo</c>, decision 1047): a window of the desk that tells the desk the bar a real program would tell (<c>ProgramDemoPage.js</c>): a name, a set-in bar of menus, meters with numbers that change
/// every second, and answers a press on a tool (its menu is open) and the drag of the window's edge. The keys below choose which bar it sends. Nothing here is used by an app.
/// </summary>
[Page("/demo/program", Permissions.Session)]
public sealed class ProgramDemoPage : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page) => page.Title("program.title").Add(new Demo());

    private sealed class Demo : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Div); h.Class("program-demo"u8); h.AttrT(Attr.Data("words"), "program.words"); h.AttrT(Attr.Data("open"), "program.open"); h.AttrT(Attr.Data("sizing"), "program.sizing");
            h.Open(Tag.P); h.T("program.note"); h.Close(Tag.P);
            foreach (var (bar, key) in new[] { ("full", "program.v.full"), ("plain", "program.v.plain"), ("old", "program.v.old"), ("colours", "program.v.colours") })
            {
                h.Open(Tag.Button); h.Set(Attr.Type, "button"); h.Class("btn"u8); h.Set(Attr.Data("bar"), bar); h.T(key); h.Close(Tag.Button);
            }
            h.Open(Tag.P); h.Class("program-said"u8); h.Set(Attr.Role, "status"); h.Close(Tag.P);
            h.Close(Tag.Div);
        }
    }
}
