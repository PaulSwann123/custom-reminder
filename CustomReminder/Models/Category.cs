namespace CustomReminder.Models;

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>ARGB hex, e.g. #FF0078D4</summary>
    public string Color { get; set; } = "#FF0078D4";

    public int? ParentId { get; set; }
    public string DisplayName { get; set; } = "";

    /// <summary>Fluent-design palette offered in the category picker.</summary>
    public static readonly (string Name, string Color)[] Palette =
    {
        ("Blue",    "#FF0078D4"),
        ("Teal",    "#FF008272"),
        ("Green",   "#FF107C10"),
        ("Orange",  "#FFCA5010"),
        ("Red",     "#FFD13438"),
        ("Purple",  "#FF5C2D91"),
        ("Magenta", "#FFB4009E"),
        ("Yellow",  "#FFF2C811"),
        ("Gray",    "#FF69797E"),
        ("Brown",   "#FF8E562E"),
        ("Pink",    "#FFE3008C"),
        ("Navy",    "#FF004E8C"),
    };
}
