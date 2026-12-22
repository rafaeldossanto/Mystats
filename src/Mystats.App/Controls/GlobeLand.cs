namespace Mystats.App.Controls;

/// <summary>
/// The land of the globe as dots: parallels 2 degrees apart, with dots 2 degrees apart along each, so they are evenly spread.
/// One bit per dot says whether there is land under it (Natural Earth 1:110m, public domain; Antarctica left out).
/// </summary>
internal static class GlobeLand
{
    private const int Step = 2;

    /// <summary>The dots over land.</summary>
    public static IReadOnlyList<GlobePlace> Dots { get; } = Read();

    /// <summary>How many dots a parallel has.</summary>
    internal static int DotsAt(int latitude) => (int)Math.Floor((360.0 / Step * Math.Cos(latitude * Math.PI / 180)) + 0.5);

    private static List<GlobePlace> Read()
    {
        byte[] bits = Convert.FromBase64String(Land);
        List<GlobePlace> dots = [];
        int bit = 0;
        for (int latitude = -89; latitude <= 89; latitude += Step)
        {
            int count = DotsAt(latitude);
            for (int i = 0; i < count; i++, bit++)
            {
                if ((bits[bit >> 3] & (1 << (bit & 7))) != 0)
                {
                    dots.Add(new GlobePlace(latitude, -180 + ((i + 0.5) * 360 / count)));
                }
            }
        }

        return dots;
    }

    private const string Land =
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABgAAAAAAAAAAAAAAAAIAAAAAAAAAAAAAAADAAAAAAAAAAAAAAAAAAAAHAAAAAAAAAAAAAAAAAAAHAAAAAAAAAAAA" +
        "AAAAAABwAAAAAAAAAAAAAAYAAAAA4AAAAAAAAAAAACCAAAAAAAAcAAAAAAAAAAAAIAABAAAAAPgAAAAAAAAAAAAAABAAAAAAAH4AAAAAAAAAAADAAwAAAAAA" +
        "APwAAAAAAAAAAICAHwAAAAAAAMA/AAAA8AAAAADg4Q8AAAAAAADAfwAAAOADAAAAwP8/AAAAAAAAAP4HAAAAPwAAAAD4/wcAAAAAAAAA/wEAAMA/AAAAAPz/" +
        "BwAAAAAAAAD+BwAAgP8wAAAA8P8/AAAAAAAAAOD/AQAA8B8GAAAA/v8HAAAAAAAAAPj/AQAA/A8HAAAA/P8DAAAAAAAAAPD/AwAA+D8MAAAAwP8DAAAAAAAA" +
        "AMD/HwAAwP/nAAAAAPg7AAAAAAAAAAD//wMAAPj/EQAAAAA+BgAAAAAAAADA//8BAAD8fwgAAAAAOAEAAAAAAAAA4P//AQAA/H8AAAAAAAACAAAAAAAAAMD/" +
        "/w8AAPj/AQAAAAAAaAAAAAAAAAAA//8/AADA/wcAAADwAPAhAAAAAAAAAPz//wAAAP8/AAAAQICABwAAAAAAAADA//8DAAD4/wMAAADmRh0AAAAAAAAAAPz/" +
        "BwAAwP9/AAAAMB4YAAAAAAAAAADA/x8AAAD4/w8AAIDhBQAAAAAAAAAAAPj/AQAAgP//AQAAKBwAAAAAAAAAAACA/wcAABb//z8AAKCBAQAAAAAAAAAAAPwH" +
        "AAD4////AQABBEAAAAAAAAAAAAD4HwAA8P///w8AAgAAAAAAAAAAAAAABAcAAOD///8zAAyAAwEAAAAAAAAAAAwAAADw////BQAO0IMBAAAAAAAAAMAHAAAA" +
        "+P//fweAA/wgAAAAAAAAAAA/AAAAAP////cDeOAHBAAAAAACAAA8AwIAAPj//98/4IdfAAAAAAAAAAB4hAEAAPD//99/wJ+/AAAAAAAAAAA8IAAAAPj//+c/" +
        "+P//BQAAAAAAAMAHAAAAAP7/f3/B//9fAAAAAAAAQD8QAAAA+P//fv7//z8AAAAAAACAPwgAAAD4///f////HwAAAAAAAPr/AAAAgP9z/////38AAAAAAAD8" +
        "/wMAAAD/Afz///8/BAAAAACA//8BAADAH4D/////0QMAAAAA/v8HAADAMeA/////JwIAAAAA//8HAADwQP3n//8/QgAAAAD4/38AAICj757///8HAAAAAPz/" +
        "PwAA4NGD+f///xgAAADA//8LAAC+r/P///8DAAAA8P+/CADA//f///8/AAAAgP//EwDA//////8fAAAA/P//AAD+//////8AAAD8//4AQP3/////DwEA4P/3" +
        "AwAD/////4EBAPh/PAAg5v///x8EYPg/PAAA5////wcB/v/DIADc////P4P//yAGgP3///+//v87hsH2////5/+fOQDf////+JeKD3Dg//8BGMcHgPp/ADDH" +
        "B0D8AQA8PgBwBAD2A4AAAHsEAAB+gADQAAAAAAA=";
}
