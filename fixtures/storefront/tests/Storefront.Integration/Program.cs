using Api;
using Catalog;

// A standalone check in the style of a smoke command. It is not an xUnit project on purpose.
decimal? quote = new QuoteHandler(new PriceList()).Quote("ada", "poster", 3);
Console.WriteLine($"quote={quote}");
return quote == 60.00m ? 0 : 1;
