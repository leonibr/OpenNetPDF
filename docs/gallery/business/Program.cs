// Fictional June deliveries. Distribute the same 150 units across 27 dispatch
// days. Each product has one delivery per day and occasionally a second unit.
var catalog = new (string Item, decimal Price, int Units)[]
{
    ("Stoneware mug", 16m, 40), ("Serving bowl", 32m, 38),
    ("Porcelain cup", 12m, 35), ("Dipping dish", 8m, 37)
};
const int days = 27;
var entries = new List<Delivery>();
for (int day = 0; day < days; day++)
{
    for (int line = 0; line < catalog.Length; line++)
    {
        int index = (day + line) % catalog.Length;
        var product = catalog[index];
        // Seven and 27 are coprime, so each product visits every slot once.
        int slot = (day * 7 + index * 5) % days;
        int quantity = product.Units / days + (slot < product.Units % days ? 1 : 0);
        entries.Add(new Delivery(new DateOnly(2026, 6, day + 1), product.Item, quantity, product.Price));
    }
}
await Invoice.WriteAsync("invoice.pdf", entries.ToArray(), CancellationToken.None);
await Statement.WriteAsync("statement.pdf", entries, CancellationToken.None);

internal sealed record Delivery(DateOnly Date, string Item, int Quantity, decimal Price)
{
    internal decimal Total => Quantity * Price;
}
