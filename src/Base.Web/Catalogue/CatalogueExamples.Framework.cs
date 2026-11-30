using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The examples of what the framework added for the first real app (1.0 step 7d): the forms of the table. The same rules as in <c>CatalogueExamples.cs</c>: the C# shown is the text between <c>// show</c> and <c>// end</c> of the method.</summary>
internal static partial class CatalogueExamples
{
    private sealed record Route(Guid Id, string Name, string Target, bool On, IReadOnlyList<Route>? Kids = null);

    private static Guid RouteId(int n) => new($"00000000-0000-7000-8000-{n:000000000000}");

    private static readonly Route[] Plain =
    [
        new(RouteId(11), "files.example.com", "192.0.2.10:8080", true),
        new(RouteId(12), "wiki.example.com", "192.0.2.11:3000", true),
        new(RouteId(13), "old.example.com", "192.0.2.12:80", false),
    ];

    [Example("Lists", "Table with groups", "Rows in folding blocks. Each group has a head with a title, a count, buttons at its right and a switch; a group that is switched off greys its rows. A group is a tbody and folds with a check box inside the fold button, so it works without script.", typeof(Table<>), typeof(TableGroup<>), typeof(TableGroups<>), typeof(TableSwitch), typeof(GroupCell))]
    private static IComponent TableGroupsExample()
    {
        // show
        Column<Route>[] columns =
        [
            new("catalog.p7d.table.name", static (ref Html h, Route r) => h.Text(r.Name)),
            new("catalog.p7d.table.target", static (ref Html h, Route r) => h.Text(r.Target)) { From = ColumnFrom.M },
        ];
        TableGroup<Route>[] groups =
        [
            new("example.com", [Plain[0], Plain[1]])
            {
                Count = 2,
                Actions = static (ref Html h) =>
                {
                    h.Open(Tag.A); h.Class("btn"u8); h.Class("mini"u8); h.Class("quiet"u8); h.Class("icon-only"u8); h.Set(Attr.Href, "/base/catalog"); h.AttrT(Attr.AriaLabel, "table.add"); h.AttrT(Attr.Title, "table.add");
                    Icon.Write(ref h, Ic.Plus);
                    h.Close(Tag.A);
                },
                Active = new TableSwitch("/base/catalog", true, "table.active", "/base/catalog"),
            },
            new("old.example.net", [Plain[2]]) { Count = 1, Active = new TableSwitch("/base/catalog", false, "table.active", "/base/catalog") },
            new("closed.example.org", [Plain[0]]) { Count = 1, Open = false },
        ];
        return new Table<Route>(new TableGroups<Route>(groups), columns, "catalog.empty.title") { LabelKey = "catalog.p7d.table.label" };
        // end
    }

    [Example("Lists", "Table as a tree", "A row with children: the children lie in a soft block under it, a second level in a block inside it, and the page gives the lists. Written straight into the buffer; the block's corners are found while it is written, without a second pass.", typeof(Table<>))]
    private static IComponent TableTreeExample()
    {
        // show
        Route[] tree =
        [
            new(RouteId(21), "files.example.com", "192.0.2.10:8080", true,
            [
                new(RouteId(22), "/static", "192.0.2.10:8081", true),
                new(RouteId(23), "/api", "192.0.2.10:9000", true, [new(RouteId(24), "/api/v1", "192.0.2.10:9001", true), new(RouteId(25), "/api/v2", "192.0.2.10:9002", true)]),
            ]),
            new(RouteId(26), "wiki.example.com", "192.0.2.11:3000", true),
        ];
        Column<Route>[] columns =
        [
            new("catalog.p7d.table.name", static (ref Html h, Route r) => h.Text(r.Name)),
            new("catalog.p7d.table.target", static (ref Html h, Route r) => h.Text(r.Target)) { From = ColumnFrom.M },
        ];
        return new Table<Route>(tree, columns, "catalog.empty.title") { LabelKey = "catalog.p7d.table.label", Children = static r => r.Kids };
        // end
    }

    [Example("Lists", "Table with detail", "A row folds open to a body that is already in the page. The fold button is a check box in a label, so it works without script; with script a click anywhere on the row opens it. DetailOpen says which rows are open when the page comes.", typeof(Table<>))]
    private static IComponent TableDetailExample()
    {
        // show
        Column<Route>[] columns =
        [
            new("catalog.p7d.table.name", static (ref Html h, Route r) => h.Text(r.Name)),
            new("catalog.p7d.table.target", static (ref Html h, Route r) => h.Text(r.Target)) { From = ColumnFrom.M },
        ];
        return new Table<Route>(Plain, columns, "catalog.empty.title")
        {
            LabelKey = "catalog.p7d.table.label",
            Detail = static (ref Html h, Route r) =>
            {
                h.Open(Tag.P); h.Class("muted"u8); h.Text("Last checked a minute ago. The answer came in 12 ms."); h.Close(Tag.P);
                h.Open(Tag.P); h.Text(r.Name); h.Text(" forwards to "); h.Open(Tag.Code); h.Text(r.Target); h.Close(Tag.Code); h.Close(Tag.P);
            },
            DetailOpen = static r => r.Name.StartsWith("wiki", StringComparison.Ordinal),
        };
        // end
    }

    [Example("Lists", "Table with a switch", "The last column is a switch. It is one small form per row that posts the opposite state, with the form token, so it works without script and without a page of its own. A row that is off is greyed, and so are its children.", typeof(Table<>), typeof(TableActive<>))]
    private static IComponent TableSwitchExample()
    {
        // show
        Column<Route>[] columns =
        [
            new("catalog.p7d.table.name", static (ref Html h, Route r) => h.Text(r.Name)),
            new("catalog.p7d.table.target", static (ref Html h, Route r) => h.Text(r.Target)) { From = ColumnFrom.M },
        ];
        return new Table<Route>(Plain, columns, "catalog.empty.title")
        {
            LabelKey = "catalog.p7d.table.label",
            Active = new TableActive<Route>("table.active", static r => r.On, static r => r.Id, "/base/catalog/", "/active", "/base/catalog"),
        };
        // end
    }
}
