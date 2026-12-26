using System.Globalization;
using OpenNetPdf;
using OpenNetPdf.Samples.Reporting;
using System.Text.Json;
using System.Text.Json.Serialization;

if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--scene"))
{
    Console.Error.WriteLine("Usage: OpenNetPdf.Samples.ReportSamples <assets-directory> <output-directory> [--scene]");
    return 1;
}

string assetsDirectory = Path.GetFullPath(args[0]);
if (!Directory.Exists(assetsDirectory))
{
    Console.Error.WriteLine($"Assets not found at '{assetsDirectory}'. Run prepare-assets.py first.");
    return 1;
}

string outputDirectory = Path.GetFullPath(args[1]);
Directory.CreateDirectory(outputDirectory);
bool includeScene = args.Length == 3;

const int White = 0xFFFFFF;

// The Grid at Dusk
const int Night = 0x0E1A2C;
const int NightRule = 0x33445C;
const int Mist = 0xC3CFDD;
const int Ember = 0xFF7A45;
const int WindBlue = 0x5E93C9;
const int Sun = 0xF7CF5B;
const int Reserve = 0x2A9D8F;
const int CoolPaper = 0xF1F3F2;
const int Slate = 0x4A586B;

// How a leaf learns summer
const int Marigold = 0xF0B94F;
const int Cream = 0xF7F1E2;
const int Forest = 0x1F3A2C;
const int Moss = 0x56695A;
const int Thread = 0xCFC8B0;
const int Scorch = 0x9A4A1C;
const int OpenLeaf = 0xA9A548;
const int LightLeaf = 0x4F8138;
const int DenseLeaf = 0x2F5E48;

// Half-hour means from 15:00 to 22:00, in MW. Every value is even or drawn only as a
// figure, so one bar of 2 MW for half an hour is exactly 1 MWh.
int[] schedule = [112, 114, 118, 126, 136, 144, 148, 146, 140, 132, 124, 116, 110, 106];
int[] solar = [38, 30, 18, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
int[] calm = [112, 114, 114, 114, 114, 112, 112, 116, 120, 122, 120, 116, 110, 106];
int[] windy = [114, 117, 122, 130, 140, 148, 152, 150, 144, 136, 128, 120, 114, 110];
int[] gap = schedule.Zip(calm, (planned, sent) => planned - sent).ToArray();

// Twelve midday canopy readings per bay, Mondays and Thursdays from 6 July 2026.
double[] openBay = [28.6, 29.4, 29.9, 30.6, 31.0, 31.3, 34.8, 35.6, 33.2, 32.1, 31.5, 31.9];
double[] lightBay = [26.2, 26.8, 27.1, 27.5, 27.7, 27.8, 29.9, 30.4, 29.0, 28.3, 28.0, 28.1];
double[] denseBay = [25.3, 25.8, 26.0, 26.4, 26.6, 26.7, 28.5, 28.9, 27.7, 27.2, 26.9, 27.0];

CheckFigures();
await BuildEnergy();
await BuildGreenhouse();
return 0;

void CheckFigures()
{
    Check(gap.Sum() / 2 == 85, "calm evening gap is 85 MWh");
    Check(gap.Max() == 36 && gap[6] == 36 && calm[6] == calm[0], "18:00 gap equals the whole ramp");
    Check(Covered(20, 60).Sum() == 60, "20 MW covers 60 MWh");
    Check(Covered(30, 90).Sum() == 81, "30 MW covers 81 MWh");
    Check(Covered(40, 120).Sum() == 85, "40 MW covers 85 MWh");
    Check(windy.Zip(schedule, (sent, planned) => sent - planned).All(over => over is >= 2 and <= 4), "windy margin is 2 to 4 MW");
    Check(Median(openBay) == 31.4 && Median(lightBay) == 27.9 && Median(denseBay) == 26.8, "canopy medians");
    Check(PerKilogram(86, 41) == 88 && PerKilogram(73, 52) == 59 && PerKilogram(69, 43) == 67, "water per kilogram");
}

async Task BuildEnergy()
{
    using var book = new Report(assetsDirectory, outputDirectory, includeScene, "The Grid at Dusk", "Lumen Coast Energy", "Fictional quarterly operating review");

    var dispatchId = Guid.Parse("45041ac9-d206-4424-a828-7c604cdb7038");
    var reserveId = Guid.Parse("2d99633e-6dd4-48ff-80bf-ce3cc8fa2a88");

    // Cover: the missing 85 MWh stand on the dark ground like lights.
    var p = book.Page(Night);
    p.Picture("wind", 0, 0, 612, 792, 0);
    p.Tint([(0, 0), (612, 0), (612, 792), (0, 792)], Night, 0.15m);
    p.Fade(0, 330, false, 30, 0.022m, Night);
    p.Fade(500, 650, true, 40, 0.055m, Night);
    p.Watermark("FICTIONAL REPORT", 48, 500, 34, Night, 0.17m, 17);
    p.Text("Lumen Coast Energy", 36, 48, 13, White, Face.Bold);
    p.Right("Operating review, Q4 2026", 576, 48, 12, White, Face.Sans);
    p.Text("The Grid", 30, 158, 112, White, Face.Bold);
    p.Text("at Dusk", 30, 263, 112, White, Face.Bold);
    p.Paragraph("The quarter beat its energy plan, yet 28 calm evenings still fell short of schedule.", 36, 592, 260, 16, 21, White);
    var coverRows = Enumerable.Range(2, 9).Select(index =>
        new SceneChartRow(Clock(index), gap[index] / 2)).ToList();
    var coverChart = new SceneChart("Cover shortfall", "marks", 36, 639, 540, 118, "#ff7a45", coverRows)
    {
        Unit = "MWh",
        DispatchSource = dispatchId,
        Marks = new SceneMarkStyle(4.4m, 3.1m, 6, "#ffffff", true, "average calm evening,", "short")
    };
    p.Chart(coverChart, () =>
    {
        p.Text($"{coverRows.Sum(row => row.Value)} MWh short", 451, 658, 19, Ember, Face.Bold);
        p.Text("average calm evening,", 451, 676, 11, White);
        p.Text("one bar per MWh", 451, 690, 11, White);
        for (int column = 0; column < coverRows.Count; column++)
        {
            decimal x = 36 + 60 * column;
            p.Marks(x, 742, 54, 0, (int)coverRows[column].Value, 4.4m, 3.1m, Ember);
            p.Center(coverRows[column].Label, x + 27, 757, 9, White, Face.Mono);
        }
    });
    p.Text("Photo: Ali Akdemir, Pexels", 36, 777, 8.5m, Mist);
    p.Right("Fictional company and data", 576, 777, 8.5m, Mist, Face.Sans);

    // Page 2: the calm evening, bar by bar, with its figures set under each column.
    p = book.Page(Night);
    p.Text("The Grid at Dusk", 36, 44, 10, Mist);
    p.Right("2", 576, 44, 10, Mist, Face.Bold);
    p.Text("On calm evenings the fleet", 35, 91, 35, White, Face.Bold);
    p.Text("misses the entire ramp", 35, 129, 35, White, Face.Bold);
    p.Paragraph("Between 15:00 and 18:00 the delivery schedule climbs 36 MW. On the 28 calm evenings of the quarter, average output at 18:00 was the same 112 MW it had been at 15:00.", 36, 156, 530, 12.5m, 18, Mist, binding: "dispatch-ramp", dispatchSource: dispatchId);

    const decimal left = 106;
    const decimal pitch = 33.5m;
    const decimal floor = 520;
    const decimal step = 3.6m;
    p.DispatchTotal(dispatchId, $"{gap.Sum() / 2} MWh", 34, 238, 44, Ember);
    p.Watermark("FICTIONAL REPORT", 406, 133, 18, White, 0.3m, 17);
    p.Text("missing from an average calm evening,", 36, 257, 11, White);
    p.Text("the total of the orange bars", 36, 271, 11, White);
    p.Text("One bar is 1 MWh", 441, 212, 11.5m, White, Face.Bold);
    var key = new[] { (Label: "Short of schedule", Color: Ember), (Label: "Wind delivered", Color: WindBlue), (Label: "Solar delivered", Color: Sun) };
    for (int row = 0; row < key.Length; row++)
    {
        decimal y = 229 + 16 * row;
        p.Marks(441, y, 15, 0, 2, step, 2.6m, key[row].Color);
        p.Text(key[row].Label, 463, y, 11.5m, White);
    }
    var dispatchFigure = new SceneFigure("dispatch", schedule.Select((_, index) => Clock(index)).ToArray(),
        ["Scheduled", "Solar", "Calm output", "Windy output"],
        schedule.Select((value, index) => new decimal[] { value, solar[index], calm[index], windy[index] }).ToArray())
    {
        DispatchId = dispatchId
    };
    p.Figure("Evening dispatch", dispatchFigure, () =>
    {
        foreach (int level in new[] { 0, 50, 100 })
        {
            decimal y = floor - level / 2 * step;
            p.Right(level == 0 ? "0 MW" : Number(level), 95, y + 3, 9, Mist, Face.Mono);
            p.Box(98, y, 5, 0.7m, Mist);
        }
        for (int i = 0; i < schedule.Length; i++)
        {
            decimal x = left + pitch * i;
            p.Marks(x, floor, 29, 0, solar[i] / 2, step, 2.6m, Sun);
            p.Marks(x, floor, 29, solar[i] / 2, (calm[i] - solar[i]) / 2, step, 2.6m, WindBlue);
            p.Marks(x, floor, 29, calm[i] / 2, gap[i] / 2, step, 2.6m, Ember);
        }
        p.Center("36 MW short", left + pitch * 6 + 14.5m, 246, 15, White, Face.Bold);

        var rows = new[]
        {
            (Label: "Schedule", Values: schedule, Color: White),
            (Label: "Calm output", Values: calm, Color: 0x9CC4EE),
            (Label: "Calm shortfall", Values: gap, Color: Ember),
            (Label: "Windy output", Values: windy, Color: Mist)
        };
        p.Text("MW, from", 36, 538, 10.5m, White, Face.Bold);
        for (int i = 0; i < schedule.Length; i++)
            p.Center(Clock(i), left + pitch * i + 14.5m, 538, 9.6m, White, Face.Mono);
        for (int row = 0; row < rows.Length; row++)
        {
            decimal y = 563 + 21 * row;
            p.Rule(36, y - 15, 540, NightRule);
            p.Text(rows[row].Label, 36, y, 10.5m, rows[row].Color, rows[row].Color == Ember ? Face.Bold : Face.Sans);
            for (int i = 0; i < schedule.Length; i++)
                p.Center(Number(rows[row].Values[i]), left + pitch * i + 14.5m, y, 11.5m, rows[row].Color, Face.Mono);
        }
        p.Rule(36, 632, 540, NightRule);
    });
    p.Text("Average power in each half hour, across 28 calm and 64 windy evenings", 36, 649, 11, Mist);

    p.Text("Windy evenings covered themselves", 36, 690, 14.5m, White, Face.Bold);
    p.Paragraph("On the other 64 evenings the wind rose as the sun set. Output ran 2 to 4 MW above schedule in every half hour.", 36, 710, 250, 11.5m, 16, Mist, binding: "dispatch-windy", dispatchSource: dispatchId);
    p.Text("The quarterly total hid the gap", 318, 690, 14.5m, White, Face.Bold);
    p.Paragraph("Output reached 268 GWh, 12 GWh over plan. The calm evenings lost 2.38 GWh between them, only 0.9% of that total.", 318, 710, 255, 11.5m, 16, Mist, binding: "dispatch-quarter", dispatchSource: dispatchId);

    // Page 3: three reserve sizes, the cost of each step, and the rule for what happens next.
    p = book.Page(CoolPaper);
    p.Picture("solar", 396, 0, 216, 196, 0.8m);
    p.Watermark("FICTIONAL REPORT", 414, 146, 18, White, 0.62m, 17);
    p.Right("Photo: Anonim Zero, Pexels", 576, 209, 8.5m, Slate, Face.Sans);
    p.Text("The Grid at Dusk", 36, 44, 10, Slate);
    p.Right("3", 376, 44, 10, Night, Face.Bold);
    p.LinkedText("Trial 30 MW.", 34, 96, 350, 42, Night, Face.Bold, "reserve-title", reserveId);
    p.LinkedText("Not 20, not 40.", 34, 140, 350, 42, Night, Face.Bold, "reserve-alternatives", reserveId);
    p.Paragraph("Approve $240,000 to lease a battery for 45 days from 18 January 2027. It would cover 81 of the 85 MWh missing from an average calm evening.", 36, 168, 338, 13, 18, Night, binding: "reserve-summary", reserveSource: reserveId);

    p.Text("What each reserve would cover", 36, 250, 18, Night, Face.Bold);
    p.Marks(36, 272, 15, 0, 2, 5, 3.8m, Reserve);
    p.Text("Covered by reserve", 57, 272, 11.5m, Night);
    p.Marks(184, 272, 15, 0, 2, 5, 3.8m, Ember);
    p.Text("Still short", 205, 272, 11.5m, Night);
    p.Right("One bar is 1 MWh", 576, 272, 11.5m, Night, Face.Sans);
    var reserve = new SceneReserveStudy(reserveId, dispatchId,
        coverRows.Select(row => row.Label).ToArray(), coverRows.Select(row => (int)row.Value).ToArray(),
        [new(20, 60, 160_000), new(30, 90, 240_000), new(40, 120, 320_000)], 1);
    p.ReserveStudy(reserve, () =>
    {
        p.Box(214, 284, 184, 212, White);
        for (int optionIndex = 0; optionIndex < reserve.Options.Length; optionIndex++)
        {
            var option = reserve.Options[optionIndex];
            int cardX = 39 + 186 * optionIndex;
            var covered = Covered(option.Power, option.Energy);
            for (int i = 0; i < 9; i++)
            {
                decimal x = cardX + 18 * i;
                p.Marks(x, 404, 15, 0, covered[i], 6, 4.7m, Reserve);
                p.Marks(x, 404, 15, covered[i], gap[i + 2] / 2 - covered[i], 6, 4.7m, Ember);
            }
            p.Rule(cardX, 405, 159, Slate);
            p.Center("16:00", cardX + 15, 419, 10, Slate, Face.Mono);
            p.Center("18:00", cardX + 79.5m, 419, 10, Slate, Face.Mono);
            p.Center("20:00", cardX + 144, 419, 10, Slate, Face.Mono);
            p.Text(Number(option.Power) + " MW", cardX, 444, 23, Night, Face.Bold);
            p.Right(Number(option.Energy) + " MWh", cardX + 159, 444, 12, Slate, Face.Sans);
            Pair(p, cardX, 468, "Covers", Number(covered.Sum()) + " of 85 MWh");
            Pair(p, cardX, 485, "Trial lease", "$" + option.Lease.ToString("N0", CultureInfo.InvariantCulture));
        }

        p.Text("The last 10 MW costs far more than the shortfall it removes", 36, 534, 18, Night, Face.Bold);
        p.Text("Lease cost for each extra MWh covered during the trial", 36, 551, 12, Slate);
        var steps = new[] { (Label: "First 20 MW", Cost: 190), (Label: "Next 10 MW", Cost: 272), (Label: "Last 10 MW", Cost: 1429) };
        for (int row = 0; row < steps.Length; row++)
        {
            decimal y = 564 + 23 * row;
            decimal length = steps[row].Cost * 0.27m;
            p.Text(steps[row].Label, 36, y + 12, 12, Night);
            p.Box(116, y, length, 16, steps[row].Cost > 310 ? Ember : Reserve);
            p.Text("$" + steps[row].Cost.ToString("N0", CultureInfo.InvariantCulture), Math.Max(116 + length, 199.7m) + 8, y + 12.5m, 13, Night, Face.Bold);
        }
        p.Box(199.2m, 560, 1.2m, 79, Night);
        p.Text("$310 charge for each MWh we fail to deliver", 206, 641, 11.5m, Night);

        p.Text("MWh covered per calm evening will set the next stage", 36, 680, 18, Night, Face.Bold);
        var gates = new[]
        {
            (Range: "Under 56", Next: "Below lease break-even: stop"),
            (Range: "56 to 72", Next: "Adjust and repeat the trial"),
            (Range: "Over 72", Next: "Full-cost procurement review")
        };
        for (int column = 0; column < gates.Length; column++)
        {
            p.Text(gates[column].Range, 36 + 186 * column, 705, 19, Night, Face.Bold);
            p.Text(gates[column].Next, 36 + 186 * column, 721, 12, Night);
        }
    });
    p.Paragraph("Fictional data, modeled on the average calm evening. We expect about 14 such evenings in 45 days. Recharging and losses are excluded here and must be costed in the review. Results are due 12 March 2027.", 36, 749, 540, 10, 13, Slate);
    await book.Save("the-grid-at-dusk.pdf");
}

async Task BuildGreenhouse()
{
    using var book = new Report(assetsDirectory, outputDirectory, includeScene, "How a leaf learns summer", "Glasshouse No. 7", "Fictional horticultural field notebook");

    // Cover: the glasshouse seen through a single leaf.
    var p = book.Page(Marigold);
    var cover = new LeafShape(222, 802, 765, 405, 27, 14);
    p.PictureIn("crops", cover.Outline(), 110, 105, 500, 697, 0.5m);
    p.Tint(cover.Half(), Forest, 0.24m);
    Veins(p, cover, 9, 2.4, Cream);
    p.Watermark("FICTIONAL TRIAL", 74, 656, 28, Forest, 0.22m, 70);
    p.Text("How a leaf", 33, 118, 80, Forest, Face.Serif);
    p.Text("learns", 33, 193, 80, Forest, Face.Serif);
    p.Text("summer", 33, 268, 80, Forest, Face.Serif);
    p.Paragraph("Three bays of spinach, two weights of shade cloth and one hot spell.", 36, 308, 176, 16, 21, Forest, Face.Serif);
    p.Text("Field notebook", 36, 698, 13, Forest, Face.Serif);
    p.Text("Glasshouse No. 7", 36, 715, 13, Forest, Face.Serif);
    p.Text("6 July to", 36, 744, 12, Forest, Face.Serif);
    p.Text("16 August 2026", 36, 760, 12, Forest, Face.Serif);
    p.Right("Photo: Mark Stebnicki, Pexels", 576, 760, 9, Forest, Face.Sans);

    var leafResultsId = Guid.Parse("c8730ce9-3618-4bed-922a-50b98d189c59");
    // Page 2: a specimen plate at true size, with every outcome under its own leaf.
    p = book.Page(Cream);
    p.Text("How a leaf learns summer", 36, 44, 11, Moss, Face.Serif);
    p.Right("2", 576, 44, 12, Forest, Face.Serif);
    p.Text("The largest leaves grew", 34, 82, 36, Forest, Face.Serif);
    p.LinkedText("under light shade", 34, 119, 540, 36, Forest, Face.Serif, "specimen-winner",
        specimenSource: leafResultsId);
    p.Paragraph("The average leaf from each bay on 16 August, life size when printed at 100%. Each spot marks one scorched leaf in every hundred.", 36, 143, 540, 13, 17, Forest, Face.Serif, "specimen-scale", specimenSource: leafResultsId);
    p.Watermark("FICTIONAL TRIAL", 134, 239, 21, Forest, 0.22m, 15);

    const double centimeter = 72 / 2.54;
    const decimal soil = 488;
    p.Box(118, soil - (decimal)(10 * centimeter), 0.8m, (decimal)(10 * centimeter), Forest);
    for (int half = 0; half <= 20; half++)
    {
        decimal y = soil - (decimal)(half * centimeter / 2);
        decimal tick = half % 2 == 0 ? 9 : 5;
        p.Box(118 - tick, y - 0.3m, tick, 0.6m, Forest);
        if (half % 4 == 0)
            p.Right(Number(half / 2) + (half == 20 ? " cm" : ""), 104, y + 3, 10, Forest, Face.Mono);
    }
    p.Box(282, 511, 142, 174, 0xE3E8C6);
    var bays = new[]
    {
        (Name: "Open bay", Length: 7.8, Spots: 22, Center: 205, Color: OpenLeaf, Bend: 5.0),
        (Name: "30% shade", Length: 10.4, Spots: 6, Center: 353, Color: LightLeaf, Bend: -6.0),
        (Name: "50% shade", Length: 9.1, Spots: 3, Center: 501, Color: DenseLeaf, Bend: 6.0)
    };
    for (int index = 0; index < bays.Length; index++)
    {
        var bay = bays[index];
        var specimen = new SceneLeafSpecimen(index, (decimal)bay.Length, bay.Spots, leafResultsId);
        p.LeafSpecimen(bay.Name + " specimen", specimen, () =>
        {
            double tall = bay.Length * centimeter;
            var leaf = new LeafShape(bay.Center, (double)soil, tall, tall * 0.46, 0, bay.Bend);
            p.Stroke([(bay.Center, (double)soil - 3), (bay.Center - 1, (double)soil + 9), (bay.Center - 4, (double)soil + 20)], 3.6, 2.4, bay.Color);
            p.Shape(leaf.Outline(), bay.Color);
            p.Tint(leaf.Half(), Forest, 0.16m);
            Veins(p, leaf, 8, 1.7, Cream);
            for (int spot = 1; spot <= bay.Spots; spot++)
            {
                var at = leaf.At(0.1 + 0.78 * (spot * 0.754878 % 1), -0.8 + 1.6 * (spot * 0.569840 % 1));
                p.Dot(at.X, at.Y, 3.9, Cream);
                p.Dot(at.X, at.Y, 2.9, Scorch);
            }
            p.Center(bay.Length.ToString("0.0", CultureInfo.InvariantCulture) + " cm", bay.Center, soil - (decimal)tall - 8, 12, Forest, Face.Mono);
            p.Center(bay.Name, bay.Center, 527, 19, Forest, Face.Serif);
        });
    }

    var measures = new[]
    {
        (Label: "Midday canopy, ^C", Values: new[] { 31.4m, 27.9m, 26.8m }),
        (Label: "Water a day, liters", Values: new[] { 86m, 73m, 69m }),
        (Label: "Harvest, kg", Values: new[] { 41m, 52m, 43m }),
        (Label: "Water per kg, liters", Values: new[] { 88m, 59m, 67m }),
        (Label: "Scorched, per 100", Values: bays.Select(bay => (decimal)bay.Spots).ToArray())
    };
    var trialResults = new SceneFigure("leaf-results",
        measures.Select(measure => measure.Label.Replace('^', '°')).ToArray(),
        bays.Select(bay => bay.Name).ToArray(),
        measures.Select(measure => measure.Values).ToArray()) { Linked = true, LeafResultsId = leafResultsId };
    p.Figure("Greenhouse trial results", trialResults, () =>
    {
        for (int row = 0; row < measures.Length; row++)
        {
            decimal y = 554 + 29 * row;
            var values = measures[row].Values;
            p.Rule(36, y - 18, 540, Thread);
            p.Text(measures[row].Label, 36, y, 11.5m, Forest);
            for (int bay = 0; bay < 3; bay++)
            {
                decimal x = bays[bay].Center - 50;
                p.Text(values[bay].ToString("0.#", CultureInfo.InvariantCulture), x, y, 17, Forest, Face.Bold);
                // Celsius has no meaningful zero, so temperature gets a difference and not a bar.
                if (row > 0)
                    p.Box(x, y + 4, 100 * values[bay] / values.Max(), 4, bays[bay].Color);
                else if (bay > 0)
                    p.Text((values[0] - values[bay]).ToString("0.0", CultureInfo.InvariantCulture) + "^ cooler", x + 44, y, 11.5m, Forest);
            }
        }
    }, "table");
    p.Paragraph("The 50% bay ran cooler and used less water a day, but yielded 9 kg less than the 30% bay. The 30% bay also needed the least water for each kilogram cut.", 36, 714, 540, 14, 19, Forest, Face.Serif, "leaf-results");

    // Page 3: the season as it happened, the choice, and what one summer cannot prove.
    p = book.Page(Cream);
    p.Text("How a leaf learns summer", 36, 44, 11, Moss, Face.Serif);
    p.Right("3", 576, 44, 12, Forest, Face.Serif);
    var arch = new List<(double X, double Y)> { (576, 298), (396, 298) };
    for (int i = 0; i <= 48; i++)
        arch.Add((486 - 90 * Math.Cos(Math.PI * i / 48), 150 - 90 * Math.Sin(Math.PI * i / 48)));
    p.PictureIn("greenhouse", arch, 396, 60, 180, 238, 0.5m);
    p.Watermark("FICTIONAL TRIAL", 208, 327, 20, Forest, 0.22m, 12);
    p.Right("Photo: Philipp Deus, Pexels", 576, 312, 9, Moss, Face.Sans);
    p.Text("The hottest day", 34, 100, 46, Forest, Face.Serif);
    p.Text("made the case", 34, 147, 46, Forest, Face.Serif);
    p.Text("for shade", 34, 194, 46, Forest, Face.Serif);
    p.Paragraph("On 30 July the open bay reached 35.6^C and the 30% bay 30.4^C. That 5.2^C gap compares with 3.5^C between their medians for the whole trial.", 36, 226, 346, 13, 18, Forest, Face.Serif, "leaf-heat");

    p.Text("Midday canopy temperature, ^C", 36, 350, 17, Forest, Face.Serif);
    var canopyFigure = new SceneFigure("canopy",
        openBay.Select((_, index) => new DateOnly(2026, 7, 6).AddDays(index / 2 * 7 + index % 2 * 3)
            .ToString("d MMM", CultureInfo.InvariantCulture)).ToArray(),
        ["Open bay", "30% shade", "50% shade"],
        openBay.Select((value, index) => new[] { (decimal)value, (decimal)lightBay[index], (decimal)denseBay[index] }).ToArray()) { Linked = true };
    p.Figure("Canopy temperature", canopyFigure, () =>
    {
        p.Box((decimal)DayX(21) - 9, 354, (decimal)(DayX(24) - DayX(21)) + 18, 186, 0xF6D695);
        foreach (int degrees in new[] { 24, 28, 32, 36 })
        {
            decimal y = (decimal)DegreeY(degrees);
            p.Rule(62, y, 438, Thread);
            p.Right(Number(degrees), 54, y + 3, 10, Forest, Face.Mono);
        }
        var openLine = Trace(openBay);
        var lightLine = Trace(lightBay);
        var denseLine = Trace(denseBay);
        p.Tint([.. openLine, .. lightLine.AsEnumerable().Reverse()], Marigold, 0.34m);
        var lines = new[]
        {
            (Name: "Open bay", Points: openLine, Color: Scorch),
            (Name: "30% shade", Points: lightLine, Color: LightLeaf),
            (Name: "50% shade", Points: denseLine, Color: DenseLeaf)
        };
        foreach (var line in lines)
        {
            p.Stroke(line.Points, 2, 2, line.Color);
            foreach (var point in line.Points)
                p.Dot(point.X, point.Y, 3, line.Color);
            p.Text(line.Name, 510, (decimal)line.Points[^1].Y + 4, 13, line.Color, Face.Serif);
        }
        p.Center("35.6", (decimal)openLine[7].X, (decimal)openLine[7].Y - 11, 11.5m, Scorch, Face.Bold);
        p.Center("30.4", (decimal)lightLine[7].X, (decimal)lightLine[7].Y - 9, 11.5m, Forest, Face.Bold);
        p.Center("28.9", (decimal)denseLine[7].X, (decimal)denseLine[7].Y + 25, 11.5m, Forest, Face.Bold);
        p.Center("Hot spell", (decimal)(DayX(21) + DayX(24)) / 2, 533, 11, Forest, Face.Serif);
        string[] weeks = ["6 Jul", "13 Jul", "20 Jul", "27 Jul", "3 Aug", "10 Aug"];
        for (int week = 0; week < weeks.Length; week++)
            p.Center(weeks[week], (decimal)DayX(7 * week), 556, 10, Forest, Face.Mono);
    });

    p.LinkedText("Back the 30% cloth", 36, 600, 254, 22, Forest, Face.Serif, "leaf-title");
    p.Paragraph("It gave the most crop for the least water per kilogram. Next summer, grow three crops and rotate the treatments, so that every bay tries all three.", 36, 623, 254, 13, 17.5m, Forest, Face.Serif, "leaf-recommendation");
    p.Text("One summer is not proof", 322, 600, 22, Forest, Face.Serif);
    p.Paragraph("Each treatment had one bay, so position may explain part of the result. Buy cloth for the whole house only if 30% out-yields open in all three crops.", 322, 623, 254, 13, 17.5m, Forest, Face.Serif);
    p.Rule(36, 722, 540, Thread);
    p.Paragraph("Fictional trial. Medians use 12 midday readings per bay. Water is the daily average over 42 days. Harvest is the fresh weight cut from each bay on 16 August.", 36, 740, 540, 10.5m, 14.5m, Moss);
    await book.Save("how-a-leaf-learns-summer.pdf");
}

void Pair(Sheet p, decimal x, decimal baseline, string label, string value)
{
    p.Text(label, x, baseline, 12, Slate);
    p.Right(value, x + 159, baseline, 12, Night, Face.Bold);
}

void Veins(Sheet p, LeafShape leaf, int pairs, double weight, int color)
{
    for (int pair = 0; pair < pairs; pair++)
    {
        double root = 0.05 + 0.8 * pair / pairs;
        foreach (int side in new[] { -1, 1 })
        {
            var vein = new List<(double X, double Y)>();
            for (int i = 0; i <= 14; i++)
            {
                double reach = i / 14.0;
                vein.Add(leaf.At(root + 0.15 * Math.Pow(reach, 1.4), side * 0.9 * reach));
            }
            p.Stroke(vein, weight * 0.62, weight * 0.2, color);
        }
    }
    var midrib = Enumerable.Range(0, 41).Select(i => leaf.At(i / 41.0, 0)).ToList();
    p.Stroke(midrib, weight * 1.5, weight * 0.3, color);
}

// Reserve runs in clock order until either its power or its stored energy limits it.
int[] Covered(int power, int energy)
{
    var covered = new int[9];
    for (int i = 0; i < covered.Length; i++)
    {
        covered[i] = Math.Min(Math.Min(gap[i + 2], power) / 2, energy);
        energy -= covered[i];
    }
    return covered;
}

List<(double X, double Y)> Trace(double[] readings) =>
    readings.Select((value, i) => (DayX(i / 2 * 7 + i % 2 * 3), DegreeY(value))).ToList();

static double DayX(int day) => 70 + 11.2 * day;

static double DegreeY(double celsius) => 540 - (celsius - 24) * 14;

static string Clock(int halfHour) =>
    TimeSpan.FromMinutes(900 + 30 * halfHour).ToString(@"hh\:mm", CultureInfo.InvariantCulture);

static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

static double Median(double[] values)
{
    var sorted = values.Order().ToArray();
    return Math.Round((sorted[5] + sorted[6]) / 2, 1);
}

static double PerKilogram(int litersPerDay, int kilograms) => Math.Round(litersPerDay * 42.0 / kilograms);

static void Check(bool holds, string claim)
{
    if (!holds)
        throw new InvalidOperationException("Report figures disagree: " + claim);
}

enum Face { Sans, Bold, Serif, Mono }

/// <summary>An ovate leaf: position runs 0 to 1 from base to tip, side runs -1 to 1 across the blade.</summary>
sealed class LeafShape(double x, double y, double length, double width, double degrees, double bend)
{
    private readonly double sin = Math.Sin(degrees * Math.PI / 180);
    private readonly double cos = Math.Cos(degrees * Math.PI / 180);

    internal (double X, double Y) At(double position, double side)
    {
        double half = position is <= 0 or >= 1
            ? 0
            : width / 2 * Math.Pow(Math.Sin(Math.PI * Math.Pow(position, 0.7)), 0.9);
        double across = side * half + bend * Math.Sin(Math.PI * position);
        double along = position * length;
        return (x + along * sin + across * cos, y - along * cos + across * sin);
    }

    internal List<(double X, double Y)> Outline() => Between(-1);

    internal List<(double X, double Y)> Half() => Between(0);

    private List<(double X, double Y)> Between(double leftSide)
    {
        var points = new List<(double X, double Y)>();
        for (int i = 0; i <= 90; i++)
            points.Add(At(i / 90.0, leftSide));
        for (int i = 89; i > 0; i--)
            points.Add(At(i / 90.0, 1));
        return points;
    }
}

sealed class Report : IDisposable
{
    private static readonly JsonSerializerOptions SceneJsonOptions = new(JsonSerializerOptions.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly PdfDocumentBuilder document = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 30_000_000 });
    private readonly Dictionary<string, PdfImage> photos = new();
    private readonly PdfFont[] fonts;
    private readonly List<Sheet> sheets = new();
    private readonly string assetsDirectory;
    private readonly string outputDirectory;
    private readonly ReportScene? scene;

    internal Report(string assetsDirectory, string outputDirectory, bool includeScene, string title, string author, string subject)
    {
        this.assetsDirectory = assetsDirectory;
        this.outputDirectory = outputDirectory;
        if (includeScene)
            scene = new ReportScene(title, author, subject, []);
        document.SetDocumentInfo(new PdfDocumentInfo { Title = title, Author = author, Subject = subject, Creator = "OpenNetPDF native report samples" });
        fonts = new[]
        {
            "Lato-Regular.ttf",
            "Lato-Bold.ttf",
            "Spectral-Regular.ttf",
            "IBMPlexMono-Regular.ttf"
        }.Select(name =>
        {
            using var input = File.OpenRead(Path.Combine(assetsDirectory, "fonts", name));
            try
            {
                return document.EmbedTrueTypeFont(input, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full });
            }
            catch (PdfException error)
            {
                throw new InvalidOperationException($"Font registration failed for {name}.", error);
            }
        }).ToArray();
    }

    internal Sheet Page(int paper)
    {
        var scenePage = scene is null ? null : new ScenePage(sheets.Count == 0 ? "Cover" : $"Page {sheets.Count + 1}", 612, 792, []);
        if (scenePage is not null)
            scene!.Pages.Add(scenePage);
        var page = new Sheet(this, new RecordingPage(document.AddPage(PdfPageSize.Letter), this, scenePage));
        page.Group("paper", "Paper", () => page.Box(0, 0, 612, 792, paper));
        if (scenePage is not null)
            scenePage.Items[0].Locked = true;
        sheets.Add(page);
        return page;
    }

    internal PdfFont Font(Face face) => fonts[(int)face];

    /// <summary>Measures text in which each ^ stands for a drawn degree ring.</summary>
    internal decimal Measure(Face face, string text, decimal size) =>
        text.Split('^').Sum(part => part.Length == 0 ? 0 : document.MeasureText(Font(face), part, size).Advance)
        + text.Count(letter => letter == '^') * size * Sheet.DegreeAdvance;

    internal (PdfImage Image, PdfImageInfo Size) Photo(string name)
    {
        if (!photos.TryGetValue(name, out var image))
        {
            using var input = File.OpenRead(Path.Combine(assetsDirectory, name + ".jpg"));
            image = document.AddJpeg(input);
            photos.Add(name, image);
        }
        return (image, document.GetImageInfo(image));
    }

    internal async Task Save(string name)
    {
        for (int i = 0; i < sheets.Count; i++)
        {
            foreach (var problem in sheets[i].Problems())
                Console.WriteLine($"LAYOUT {name} page {i + 1}: {problem}");
        }
        await using var output = File.Create(Path.Combine(outputDirectory, name));
        var report = await document.SaveAsync(output, new PdfSaveOptions { LeaveOpen = true });
        Console.WriteLine($"{name} / {report.PageCount} pages / {report.BytesWritten:N0} bytes");
        if (scene is not null)
        {
            await using var sceneOutput = File.Create(Path.Combine(outputDirectory, Path.ChangeExtension(name, ".json")));
            await JsonSerializer.SerializeAsync(sceneOutput, scene, SceneJsonOptions);
        }
    }

    public void Dispose() => document.Dispose();
}

/// <summary>A Letter page measured in points from the top left corner.</summary>
sealed class Sheet(Report report, RecordingPage page)
{
    private readonly List<(string Text, decimal Left, decimal Top, decimal Right, decimal Bottom)> placed = new();

    internal void Group(string kind, string name, Action draw) => page.Item(kind, name, draw);

    internal void Chart(SceneChart chart, Action draw) => page.Item("chart", chart.Title, draw, chart: chart);

    internal void DispatchTotal(Guid source, string text, decimal x, decimal baseline, decimal size, int color) =>
        page.Item("text", text, () => DrawText(text, x, baseline, size, color, Face.Bold), dispatchTotalSource: source);

    internal void ReserveStudy(SceneReserveStudy reserve, Action draw) =>
        page.Item("chart", "Battery lease scenarios", draw, reserveStudy: reserve);

    internal void LeafSpecimen(string name, SceneLeafSpecimen specimen, Action draw) =>
        page.Item("specimen", name, draw, leafSpecimen: specimen);

    internal void Figure(string name, SceneFigure figure, Action draw, string kind = "chart") =>
        page.Item(kind, name, draw, figure: figure);

    internal void Text(string text, decimal x, decimal baseline, decimal size, int color, Face face = Face.Sans) =>
        Group("text", text, () => DrawText(text, x, baseline, size, color, face));

    private void DrawText(string text, decimal x, decimal baseline, decimal size, int color, Face face)
    {
        decimal cursor = x;
        var parts = text.Split('^');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                Degree(cursor + size * DegreeAdvance / 2, baseline - size * 0.56m, (double)size, color);
                cursor += size * DegreeAdvance;
            }
            if (parts[i].Length == 0)
                continue;
            Fill(color);
            page.DrawText(face, parts[i], Q(cursor), Q(792 - baseline), size);
            cursor += report.Measure(face, parts[i], size);
        }
        placed.Add((text, x, baseline - size * 0.7m, x + report.Measure(face, text, size), baseline + size * 0.2m));
    }

    internal const decimal DegreeAdvance = 0.34m;

    private void Degree(decimal x, decimal y, double size, int color) =>
        Stroke(Enumerable.Range(0, 25).Select(i =>
            ((double)x + size * 0.1 * Math.Cos(Math.PI * i / 12), (double)y + size * 0.1 * Math.Sin(Math.PI * i / 12))).ToList(),
            size * 0.055, size * 0.055, color);

    internal void Right(string text, decimal x, decimal baseline, decimal size, int color, Face face) =>
        Text(text, x - report.Measure(face, text, size), baseline, size, color, face);

    internal void Center(string text, decimal x, decimal baseline, decimal size, int color, Face face) =>
        Text(text, x - report.Measure(face, text, size) / 2, baseline, size, color, face);

    internal void LinkedText(string text, decimal x, decimal baseline, decimal width, decimal size,
        int color, Face face, string binding, Guid? reserveSource = null, Guid? specimenSource = null) =>
        page.Item("paragraph", text, () => DrawText(text, x, baseline, size, color, face),
            new SceneTextBlock(text, x, baseline, width, size, size * 1.2m, (int)face, color)
            { Binding = binding, ReserveSource = reserveSource, SpecimenSource = specimenSource });

    internal void Paragraph(string text, decimal x, decimal baseline, decimal width, decimal size, decimal leading,
        int color, Face face = Face.Sans, string? binding = null, Guid? dispatchSource = null, Guid? reserveSource = null, Guid? specimenSource = null) =>
        page.Item("paragraph", text, () => DrawParagraph(text, x, baseline, width, size, leading, color, face),
            new SceneTextBlock(text.Replace('^', '°'), x, baseline, width, size, leading, (int)face, color)
            { Binding = binding, DispatchSource = dispatchSource, ReserveSource = reserveSource, SpecimenSource = specimenSource });

    private void DrawParagraph(string text, decimal x, decimal baseline, decimal width, decimal size, decimal leading, int color, Face face)
    {
        var line = "";
        foreach (var word in text.Split(' '))
        {
            var next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && report.Measure(face, next, size) > width)
            {
                Text(line, x, baseline, size, color, face);
                baseline += leading;
                line = word;
            }
            else
                line = next;
        }
        Text(line, x, baseline, size, color, face);
    }

    /// <summary>Lists text that overlaps other text or leaves the printable area.</summary>
    internal IEnumerable<string> Problems()
    {
        for (int i = 0; i < placed.Count; i++)
        {
            var a = placed[i];
            if (a.Left < 24 || a.Right > 588 || a.Top < 24 || a.Bottom > 782)
                yield return $"outside margins: '{a.Text}'";
            for (int j = i + 1; j < placed.Count; j++)
            {
                var b = placed[j];
                if (a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom)
                    yield return $"overlap: '{a.Text}' and '{b.Text}'";
            }
        }
    }

    internal void Box(decimal left, decimal top, decimal width, decimal height, int color) =>
        Group("shape", "Rectangle", () => DrawBox(left, top, width, height, color));

    private void DrawBox(decimal left, decimal top, decimal width, decimal height, int color)
    {
        Fill(color);
        Rect(left, top, width, height);
        page.Fill(PdfFillRule.Nonzero);
    }

    internal void Rule(decimal x, decimal top, decimal width, int color) => Box(x, top, width, 0.65m, color);

    /// <summary>Stacks equal bars upward from a floor, skipping the first few positions.</summary>
    internal void Marks(decimal x, decimal floor, decimal width, int skip, int count, decimal pitch, decimal height, int color) =>
        Group("shape", "Bar marks", () => DrawMarks(x, floor, width, skip, count, pitch, height, color));

    private void DrawMarks(decimal x, decimal floor, decimal width, int skip, int count, decimal pitch, decimal height, int color)
    {
        if (count <= 0)
            return;
        Fill(color);
        for (int i = skip; i < skip + count; i++)
            Rect(x, floor - i * pitch - height, width, height);
        page.Fill(PdfFillRule.Nonzero);
    }

    internal void Shape(IReadOnlyList<(double X, double Y)> points, int color) =>
        Group("shape", "Vector shape", () => DrawShape(points, color));

    private void DrawShape(IReadOnlyList<(double X, double Y)> points, int color)
    {
        Fill(color);
        Outline(points);
        page.Fill(PdfFillRule.Nonzero);
    }

    internal void Tint(IReadOnlyList<(double X, double Y)> points, int color, decimal alpha) => Group("shape", "Tint", () => DrawScoped(() =>
    {
        page.SetTransparency(new PdfTransparencyOptions { NonstrokingAlpha = alpha });
        Shape(points, color);
    }));

    internal void Dot(double x, double y, double radius, int color) =>
        Shape(Enumerable.Range(0, 20).Select(i =>
            (x + radius * Math.Cos(Math.PI * i / 10), y + radius * Math.Sin(Math.PI * i / 10))).ToList(), color);

    /// <summary>Draws a line as a filled ribbon, so its weight can taper from start to end.</summary>
    internal void Stroke(IReadOnlyList<(double X, double Y)> points, double startWeight, double endWeight, int color)
    {
        var near = new List<(double X, double Y)>();
        var far = new List<(double X, double Y)>();
        for (int i = 0; i < points.Count; i++)
        {
            var before = points[Math.Max(i - 1, 0)];
            var after = points[Math.Min(i + 1, points.Count - 1)];
            double dx = after.X - before.X;
            double dy = after.Y - before.Y;
            double reach = Math.Max(Math.Sqrt(dx * dx + dy * dy), 0.0001);
            double half = (startWeight + (endWeight - startWeight) * i / (points.Count - 1)) / 2;
            near.Add((points[i].X - dy / reach * half, points[i].Y + dx / reach * half));
            far.Add((points[i].X + dy / reach * half, points[i].Y - dx / reach * half));
        }
        far.Reverse();
        near.AddRange(far);
        Shape(near, color);
    }

    /// <summary>Builds a smooth full-width gradient from overlapping sheets of one faint tint.</summary>
    internal void Fade(decimal top, decimal bottom, bool darkerBelow, int layers, decimal alpha, int color) => Group("shape", "Photo fade", () => DrawScoped(() =>
    {
        page.SetTransparency(new PdfTransparencyOptions { NonstrokingAlpha = alpha });
        for (int i = 0; i < layers; i++)
        {
            decimal edge = top + (bottom - top) * (i + 1) / layers;
            if (darkerBelow)
                Box(0, edge, 612, 792 - edge, color);
            else
                Box(0, 0, 612, edge, color);
        }
    }));

    internal void Picture(string name, decimal x, decimal top, decimal width, decimal height, decimal focus)
    {
        double left = (double)x, right = (double)(x + width), upper = (double)top, lower = (double)(top + height);
        PictureIn(name, [(left, lower), (right, lower), (right, upper), (left, upper)], x, top, width, height, focus);
    }

    /// <summary>Fills the given frame with a photo and shows only the part inside the outline.</summary>
    internal void PictureIn(string name, IReadOnlyList<(double X, double Y)> outline, decimal x, decimal top, decimal width, decimal height, decimal focus)
    {
        var (image, size) = report.Photo(name);
        decimal scale = Math.Max(width / size.PixelWidth, height / size.PixelHeight);
        decimal drawWidth = size.PixelWidth * scale;
        decimal drawHeight = size.PixelHeight * scale;
        Group("image", name, () => DrawScoped(() =>
        {
            Outline(outline);
            page.Clip(PdfFillRule.Nonzero);
            page.EndPath();
            page.DrawImage(name, image, Q(x - (drawWidth - width) / 2), Q(792 - top - drawHeight + (drawHeight - height) * focus),
                Q(drawWidth), Q(drawHeight));
        }));
    }

    internal void Watermark(string text, decimal x, decimal baseline, decimal size, int color, decimal alpha, double degrees)
    {
        decimal cos = Q((decimal)Math.Cos(degrees * Math.PI / 180));
        decimal sin = Q((decimal)Math.Sin(degrees * Math.PI / 180));
        Group("watermark", text, () => DrawScoped(() =>
        {
            page.SetTransparency(new PdfTransparencyOptions { NonstrokingAlpha = alpha });
            page.Transform(cos, sin, -sin, cos, x, 792 - baseline);
            Fill(color);
            page.DrawText(Face.Bold, text, 0, 0, size);
        }));
    }

    private void DrawScoped(Action draw)
    {
        page.SaveGraphicsState();
        draw();
        page.RestoreGraphicsState();
    }

    private void Outline(IReadOnlyList<(double X, double Y)> points)
    {
        page.MoveTo(Q((decimal)points[0].X), Q(792 - (decimal)points[0].Y));
        for (int i = 1; i < points.Count; i++)
            page.LineTo(Q((decimal)points[i].X), Q(792 - (decimal)points[i].Y));
        page.ClosePath();
    }

    private void Rect(decimal x, decimal top, decimal w, decimal h)
    {
        decimal y = 792 - top;
        page.MoveTo(Q(x), Q(y - h));
        page.LineTo(Q(x + w), Q(y - h));
        page.LineTo(Q(x + w), Q(y));
        page.LineTo(Q(x), Q(y));
        page.ClosePath();
    }

    private void Fill(int rgb) => page.SetFillRgb(Q((rgb >> 16) / 255m),
        Q(((rgb >> 8) & 255) / 255m), Q((rgb & 255) / 255m));

    private static decimal Q(decimal value) => decimal.Round(value, 6);
}
