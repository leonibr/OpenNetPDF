"""Build a local, static sample gallery from the verified NuGet feed."""
import argparse
import hashlib
from html import escape
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from zipfile import ZipFile, ZIP_DEFLATED

import pymupdf

source = Path(__file__).resolve().parent
root = source.parents[1]
artifacts = root / "artifacts"
reports = root / "samples/OpenNetPdf.Samples.ReportSamples"
assets = artifacts / "report-samples/assets"
version = "0.1.0"


def run(work, *args):
    subprocess.run(args, cwd=work, check=True)


def quickstart():
    markdown = (root / "README.md").read_text(encoding="utf8")
    return re.search(r"```csharp\s+(.+?)```", markdown, re.S).group(1)


def consumer(work, output, name, package, feed, files, arguments=()):
    """Install from one feed, compile the downloadable sources and execute."""
    directory = work / name
    directory.mkdir()
    project = directory / f"{name}.csproj"
    project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="{package}" Version="{version}" />
  </ItemGroup>
</Project>
""")
    for path in files:
        shutil.copy(path, directory)
    if name == "Chart":
        (directory / "Program.cs").write_text(quickstart(), encoding="utf8")
    instructions = f"""# OpenNetPDF {name} sample

Use a .NET 10 SDK. Run these commands from the extracted project directory
to restore version {version} from NuGet.org. For a local feed, replace the restore
command with `dotnet restore --source "/absolute/path/to/packages"`, pointing
to the folder containing the two .nupkg files.

```sh
dotnet restore
"""
    if name == "Reports":
        instructions += """python3 prepare-assets.py assets
dotnet run -c Release --no-restore -- assets output
```

The Python script downloads the necessary fonts and photos. See CREDITS.md.
"""
    else:
        instructions += """dotnet run -c Release --no-restore
```

Find the generated PDFs in this directory.
"""
    (directory / "README.md").write_text(instructions, encoding="utf8")
    if name == "Reports":
        credits = (reports / "README.md").read_text(encoding="utf8").split("## Asset credits", 1)[1]
        (directory / "CREDITS.md").write_text("# Asset credits" + credits, encoding="utf8")
    for filename in ("LICENSE", "THIRD-PARTY-NOTICES"):
        shutil.copy(root / filename, directory)
    with ZipFile(output / f"{name}.zip", "w", ZIP_DEFLATED) as archive:
        for path in sorted(directory.iterdir()):
            archive.write(path, path.name)
    # Use only the .NET SDK defaults and the files in the downloadable project.
    (directory / "Directory.Build.props").write_text("<Project />")
    run(directory, "dotnet", "restore", "--source", feed, "--packages", work / "cache")
    run(directory, "dotnet", "run", "-c", "Release", "--no-restore", "--", *arguments)
    for path in directory.glob("*.pdf"):
        shutil.copy(path, output)


def card(output, stem, title, description, sample, package):
    path = output / (stem + ".pdf")
    with pymupdf.open(path) as pdf:
        count = len(pdf)
        if (sample == "Reports" or stem == "statement") and count != 3:
            raise ValueError(f"Unexpected page count for {stem}")
        if stem in ("letter", "invoice") and count != 1:
            raise ValueError(f"Expected one page for {stem}")
        if sample == "Business":
            if not all("Amount (USD)" in page.get_text() for page in pdf):
                raise ValueError("Missing table header")
            if not all(value in pdf[-1].get_text() for value in ("Total due", "2,572.00")):
                raise ValueError("Missing total")
        if stem == "statement":
            for index, page in enumerate(pdf):
                text = page.get_text()
                first = 6101 + index * 36
                references = re.findall(r"HC-(\d{4})", text)
                if references != [str(i) for i in range(first, first + 36)]:
                    raise ValueError(f"Incorrect statement delivery order on page {index + 1}")
                balances = ("0.00", "868.00", "1,740.00", "2,572.00")
                expected = (balances[index], ("868.00", "872.00", "832.00")[index], balances[index + 1])
                if tuple(re.findall(r"USD\s+([0-9,.]+)", text)) != expected or f"Page {index + 1} of 3" not in text:
                    raise ValueError(f"Incorrect statement balances or numbering on page {index + 1}")
        if stem == "invoice":
            if len(pdf[0].get_images()) != 1 or not all(label in pdf[0].get_text() for label in
                    ("Harbor Ceramics", "15 July 2026", "Stoneware mug", "Serving bowl", "Porcelain cup", "Dipping dish")):
                raise ValueError("Missing invoice image, customer details or line items")
        if stem == "letter" and len(pdf[0].get_drawings()) != 6:
            raise ValueError("Missing chart bars")
        images = []
        for i in range(min(count, 2)):
            filename = f"{stem}-{i+1}.png"
            pdf[i].get_pixmap(matrix=pymupdf.Matrix(1.1, 1.1)).save(output / filename)
            images.append(f'<img src="{filename}" alt="{title}, page {i+1}">')
    return f"""<article>
    <a class="pages" href="{path.name}" aria-label="Open {title}">{''.join(images)}</a>
    <div><small>{package} &nbsp; / &nbsp; {count} page{'s' if count > 1 else ''} &nbsp; / &nbsp; {path.stat().st_size / 1024:,.1f} KiB</small>
    <h2>{title}</h2><p>{description}</p>
    <nav aria-label="{title} downloads"><a class="button" href="{path.name}" download>Download PDF</a>
    <a href="{sample}.zip" download>C# project (.zip)</a></nav></div></article>"""


def build(feed, benchmark, benchmark_feed):
    with tempfile.TemporaryDirectory(dir=artifacts) as temp:
        work = Path(temp)
        output = work / "site"
        output.mkdir()
        consumer(work, output, "Chart", "OpenNetPdf", feed, [])
        consumer(work, output, "Business", "OpenNetPdf.Layout", feed, [
            *sorted((source / "business").glob("*.cs")), source / "business/stoneware.jpg",
            *(assets / "fonts" / name for name in ("Spectral-Regular.ttf", "spectral-OFL.txt",
                "Lato-Regular.ttf", "Lato-Bold.ttf", "lato-OFL.txt"))])
        consumer(work, output, "Reports", "OpenNetPdf", feed, [
            *reports.glob("*.cs"), reports / "prepare-assets.py"], [assets, "."])
        examples = [
            ("the-grid-at-dusk", "The Grid at Dusk", "Follow an evening power shortfall through three battery scenarios. Embedded photos, vector charts and a translucent watermark demonstrate experimental graphics features.", "Reports", "Core + experimental graphics"),
            ("how-a-leaf-learns-summer", "How a Leaf Learns Summer", "Compare three shade treatments in a fictional greenhouse. Print at actual size to use the leaf ruler. This report combines clipped images, custom fonts and experimental transparency.", "Reports", "Core + experimental graphics"),
            ("invoice", "Harbor Ceramics invoice", "Group 108 fictional ceramic deliveries by item and calculate each line total in C#. A ceramics image, measured columns and a highlighted balance share a single page.", "Business", "Core"),
            ("statement", "Harbor Ceramics statement", "Follow 108 deliveries over three pages. Each page shows 36 rows, a subtotal and a running balance that reconciles with the invoice.", "Business", "Layout"),
            ("letter", "Your first chart", "Six filled paths form a bar chart on a US Letter page. Try changing the heights and colors in the starter project.", "Chart", "Core")]
        cards = "".join(card(output, *example) for example in examples)
        snippet = quickstart()
        links = ""
        if benchmark:
            directory = artifacts / "preview-benchmark"
            expected = (directory / "package.sha256").read_text().strip()
            manifest = (directory / "results.md").read_text(encoding="utf8").splitlines()
            package = re.compile(rf"{re.escape(expected)}  (OpenNetPdf\.[0-9A-Za-z.+-]+\.nupkg)")
            matches = [match[1] for line in manifest if (match := package.fullmatch(line))]
            if len(matches) != 1:
                raise ValueError("The benchmark report must identify exactly one Core package for its recorded hash.")
            archive = benchmark_feed / matches[0]
            if hashlib.sha256(archive.read_bytes()).hexdigest() != expected:
                raise ValueError("The Core package does not match the benchmark report.")
            (output / "benchmark").mkdir()
            for filename in ("index.html", "comparison.pdf", "results.md"):
                shutil.copy(directory / filename, output / "benchmark")
            links = (source / "benchmark.html").read_text(encoding="utf8")
        html = (source / "index.html").read_text(encoding="utf8").replace("{{cards}}", cards)
        html = html.replace("{{code}}", escape(snippet)).replace("{{benchmark}}", links)
        (output / "index.html").write_text(html.replace("{{version}}", version), encoding="utf8")
        shutil.copy(source / "site.css", output)
        shutil.copy(root / "docs/brand/opennetpdf.svg", output)
        for family in ("lato", "ibmplexmono", "spectral"):
            shutil.copy(assets / "fonts" / f"{family}-OFL.txt", output)
        destination = artifacts / "gallery"
        backup = work / "previous"
        if destination.exists():
            destination.rename(backup)
        try:
            output.rename(destination)
        except OSError:
            if backup.exists():
                backup.rename(destination)
            raise
        print(destination / "index.html")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--feed", type=Path, default=artifacts / "packages")
    parser.add_argument("--benchmark", action="store_true")
    parser.add_argument("--benchmark-feed", type=Path, help="Feed containing the measured package (defaults to --feed).")
    args = parser.parse_args()
    build(args.feed.resolve(), args.benchmark, (args.benchmark_feed or args.feed).resolve())
