using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The examples of the parts of an app of documents (<c>DocGrid</c>, <c>DocFolder</c>, <c>DocBeside</c>, the marks of <c>DocView</c>). Everything shown is made up. Same rules as <c>CatalogueExamples.cs</c>: the C# shown is the text between <c>// show</c> and <c>// end</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Icons and marks", "Document tiles", "Documents as whole A4 pages (210:297, so nothing jumps) with their facts under them: two on a phone, about 188 px wide on a laptop, about 236 px from 1600 px. The title (it wraps and is not cut), at most two muted lines, a badge, from 2 pages a label on the picture and, after a search, a quoted snippet with the words marked. A long receipt is shown whole; without a picture, or when it cannot be loaded, a quiet card with the file icon. The whole tile is one link. No script.", typeof(DocGrid), typeof(DocTile), typeof(DocHit), Wide = true)]
    private static IComponent DocGridExample()
    {
        // show
        return new DocGrid(
            new DocTile("/base/catalog", "Invoice, furniture shop") { Picture = "/base/catalog/sample/doc-1.svg", Lines = ["Moebelhaus Eiche (made up)", "3 December"], Pages = 3, Tag = Badge.Wait("catalog.docs.due") },
            new DocTile("/base/catalog", "Market receipt") { Picture = "/base/catalog/sample/receipt-1.svg", Lines = ["Markt Sonnenhof (made up)", "1 December"], Tag = Badge.Ok("catalog.docs.paid") },
            new DocTile("/base/catalog", "Delivery note") { Picture = "/base/catalog/sample/doc-2.svg", Lines = ["Moebelhaus Eiche (made up)", "28 November"], Hit = new DocHit("1 Regal Eiche, 1 Tisch rund, Ware erhalten", "eiche", "tisch") },
            new DocTile("/base/catalog", "Annual statement of the household contents insurance with all changes to the tariff and Hausratversicherungsbedingungen") { Lines = ["No picture yet", "20 November"] });
        // end
    }
}
