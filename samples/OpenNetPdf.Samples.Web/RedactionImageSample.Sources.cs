using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RedactionImageSample
{
    // Original bounded image teaching inputs. This producer assigns every object
    // and xref position; it neither scans a supplied PDF nor performs redaction.
    private static byte[] Source(string recipe)
    {
        if (recipe.StartsWith("square-ap-", StringComparison.Ordinal)) return SquareAppearanceSource(recipe);
        if (recipe.StartsWith("group-jpx-alpha-", StringComparison.Ordinal)) return GroupIntrinsicAlphaSource(recipe);
        if (recipe.StartsWith("group-hardmask-", StringComparison.Ordinal)) return GroupHardMaskSource(recipe);
        if (recipe.StartsWith("group-softmask-", StringComparison.Ordinal)) return GroupSoftMaskSource(recipe);
        if (recipe.StartsWith("widget-group-ap-", StringComparison.Ordinal)) return WidgetGroupAppearanceSource(recipe);
        if (recipe.StartsWith("checkbox-ap-", StringComparison.Ordinal)) return CheckboxWidgetAppearanceSource(recipe);
        if (recipe.StartsWith("widget-ap-", StringComparison.Ordinal)) return WidgetAppearanceSource(recipe);
        if (recipe.StartsWith("stamp-group-ap-", StringComparison.Ordinal)) return StampAppearanceGroupSource(recipe);
        if (recipe.StartsWith("pattern-group-", StringComparison.Ordinal)) return PatternGroupSource(recipe);
        if (recipe.StartsWith("group-image-", StringComparison.Ordinal)) return GroupImageSource(recipe);
        if (recipe.StartsWith("stamp-ap-", StringComparison.Ordinal)) return StampAppearanceSource(recipe);
        if (recipe.StartsWith("pattern-cell-", StringComparison.Ordinal)) return PatternSource(recipe);
        if (recipe.StartsWith("hardmask-gray8-", StringComparison.Ordinal)
            || recipe.StartsWith("hardmask-rgb8-", StringComparison.Ordinal)
            || recipe.StartsWith("hardmask-cmyk8-", StringComparison.Ordinal)) return HardMaskSource(recipe);
        if (recipe is "jpx-alpha-page" or "jpx-alpha-form-shared" or "jpx-alpha-sample-refusal"
            or "jpx-alpha-crop-refusal" or "jpx-alpha-associated-refusal"
            or "jpx-intrinsic-alpha-sample" or "jpx-intrinsic-alpha-form-shared"
            or "jpx-intrinsic-alpha-crop-refusal" or "jpx-intrinsic-alpha-associated-refusal"
            or "jpx-intrinsic-alpha-crop" or "jpx-intrinsic-alpha-crop-sample"
            or "jpx-intrinsic-alpha-crop-form-shared" or "jpx-intrinsic-alpha-crop-uncertifiable-source")
            return JpxAlphaSource(recipe);
        if (recipe.StartsWith("jpx-gray-alpha-", StringComparison.Ordinal)) return JpxAlphaSource(recipe, gray: true);
        var objects = new List<string>();
        int Add(string value) { objects.Add(value); return objects.Count; }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";
        string Stream(string body, string entries) => "<< /Length " + Encoding.ASCII.GetByteCount(body).ToString(CultureInfo.InvariantCulture)
            + " " + entries + " >>\nstream\n" + body + "endstream";
        int catalog = Add(""); int tree = Add(""); int page = Add("");
        const string rgb = "FF0000 00FF00 0000FF FFFFFF>\n";
        const string graySamples = "00 40 80 FF>\n";
        const string graySamples16 = "0000 FFFF 4000 8000>\n";
        const string stencilSamples = "40 80>\n";
        const string cmykSamples = "00 00 00 00 FF 00 00 00 00 00 FF 00 00 00 00 FF>\n";
        const string cmykSamples16 = "0000 0000 0000 0000 FFFF 0000 0000 0000 0000 0000 FFFF 0000 0000 0000 0000 FFFF>\n";
        int precision = recipe.StartsWith("stencil-erase-",StringComparison.Ordinal)?1:recipe.Contains("sample-low-",StringComparison.Ordinal)?recipe.Contains("gray1",StringComparison.Ordinal)||recipe.Contains("rgb1",StringComparison.Ordinal)||recipe.Contains("cmyk1",StringComparison.Ordinal)?1:
            recipe.Contains("gray2",StringComparison.Ordinal)||recipe.Contains("rgb2",StringComparison.Ordinal)||recipe.Contains("cmyk2",StringComparison.Ordinal)?2:4:
            recipe.Contains("16",StringComparison.Ordinal)?16:recipe switch { "stencil-xobject" or "stencil-inline" or "gray1" or "rgb1" => 1, "gray2" or "rgb2" => 2,
            "gray4" or "rgb4" => 4, "gray16" or "rgb16" or "sample-gray16-reverse" or "sample-gray16-inline-reverse" or "sample-rgb16-reverse" or "sample-rgb16-inline-reverse" or "sample-cmyk16" or "sample-cmyk16-inline" or "sample-cmyk16-reverse" or "sample-cmyk16-inline-reverse" => 16, _ => 8 };
        bool colorKeySample=recipe.StartsWith("color-key-sample-",StringComparison.Ordinal);
        bool partialDecode=recipe.Contains("sample-decode-",StringComparison.Ordinal);
        bool gray = recipe.StartsWith("gray", StringComparison.Ordinal) || recipe.StartsWith("sample-gray", StringComparison.Ordinal)
            ||recipe.StartsWith("sample-low-gray",StringComparison.Ordinal)
            ||partialDecode&&recipe.Contains("-gray",StringComparison.Ordinal)
            ||colorKeySample&&recipe.Contains("-gray",StringComparison.Ordinal);
        bool stencil = recipe is "stencil-xobject" or "stencil-inline" || recipe.StartsWith("stencil-erase-",StringComparison.Ordinal);
        bool stencilErasure=recipe.StartsWith("stencil-erase-",StringComparison.Ordinal);
        bool reverseStencil=stencilErasure&&recipe.Contains("reversed",StringComparison.Ordinal);
        bool cmyk = recipe is "sample-cmyk" or "sample-cmyk-inline" or "sample-cmyk16" or "sample-cmyk16-inline" or "sample-cmyk-reverse" or "sample-cmyk-inline-reverse" or "sample-cmyk16-reverse" or "sample-cmyk16-inline-reverse" or "color-key-cmyk-xobject" or "color-key-cmyk-inline" or "cmyk-remove-xobject" or "cmyk-remove-inline"
            ||colorKeySample&&recipe.Contains("-cmyk",StringComparison.Ordinal)||recipe.StartsWith("sample-low-cmyk",StringComparison.Ordinal)
            ||partialDecode&&recipe.Contains("-cmyk",StringComparison.Ordinal);
        bool reverseCmyk = recipe is "sample-cmyk-reverse" or "sample-cmyk-inline-reverse" or "sample-cmyk16-reverse" or "sample-cmyk16-inline-reverse";
        bool reverseDevice = reverseCmyk || recipe is "sample-gray-reverse" or "sample-gray-inline-reverse" or "sample-gray16-reverse" or "sample-gray16-inline-reverse" or "sample-rgb-reverse" or "sample-rgb-inline-reverse" or "sample-rgb16-reverse" or "sample-rgb16-inline-reverse";
        string colorName = gray ? "DeviceGray" : cmyk ? "DeviceCMYK" : "DeviceRGB";
        string inlineColor = gray ? "G" : cmyk ? "CMYK" : "RGB";
        string samples = recipe switch {
            "gray1" => "40 80>\n", "gray2" => "30 60>\n", "gray4" => "0F 5A>\n",
            "gray8" => "00 40 80 FF>\n", "gray16" => "0000 FFFF 4000 8000>\n",
            "sample-gray-reverse" or "sample-gray-inline-reverse" => graySamples,
            "sample-gray16-reverse" or "sample-gray16-inline-reverse" => graySamples16,
            "stencil-xobject" or "stencil-inline" => stencilSamples,
            "sample-rgb-reverse" or "sample-rgb-inline-reverse" => rgb,
            "sample-rgb16-reverse" or "sample-rgb16-inline-reverse" => "FFFF 0000 0000 0000 FFFF 0000 0000 0000 FFFF FFFF FFFF FFFF>\n",
            "rgb1" => "88 3C>\n", "rgb2" => "C0C0 0FF0>\n", "rgb4" => "F000F0 00FFFF>\n",
            "rgb16" => "FFFF 0000 0000 0000 FFFF 0000 0000 0000 FFFF FFFF FFFF FFFF>\n",
            "sample-cmyk" or "sample-cmyk-inline" => cmykSamples,
            "cmyk-remove-xobject" or "cmyk-remove-inline" => cmykSamples,
            "sample-cmyk16" or "sample-cmyk16-inline" => cmykSamples16, _ => rgb
        };
        if(partialDecode)samples=gray?graySamples:cmyk?cmykSamples:rgb;
        if(stencilErasure)samples=stencilSamples;
        if(recipe.Contains("sample-low-",StringComparison.Ordinal))samples=LowBitSamples(precision,cmyk?4:gray?1:3);
        if(recipe is "color-key-cmyk-xobject" or "color-key-cmyk-inline") samples="FF 00 00 00 00 FF 00 00 00 00 FF 00 00 00 00 FF>\n";
        string rgbEntries = stencil ? "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ImageMask true /Filter /ASCIIHexDecode"
            : "/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent "
                + precision.ToString(CultureInfo.InvariantCulture) + " /ColorSpace /" + colorName + " /Filter /ASCIIHexDecode";
        bool softMaskCrop = recipe is "softmask-crop" or "softmask-crop-sample" or "softmask-shared";
        bool softMaskRemove = recipe.StartsWith("softmask-remove", StringComparison.Ordinal);
        int mask = recipe == "soft-mask" || softMaskCrop || softMaskRemove ? Add(Stream("00 40 80 FF>\n",
            "/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceGray /Filter /ASCIIHexDecode"
                + (softMaskRemove ? " /Decode [0 1] /Interpolate false" : ""))) : 0;
        int hardMask = recipe is "hardmask-remove" or "hardmask-shared"
            ? Add(Stream("40 80>\n", "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ImageMask true /Filter /ASCIIHexDecode")) : 0;
        string decodePairs = gray ? "1 0" : cmyk ? "1 0 1 0 1 0 1 0" : "1 0 1 0 1 0";
        if(partialDecode)decodePairs=gray?"0 0.5":cmyk?"0 0.5 0.5 0 0 0.25 0.5 1":"0 0.5 0 0.75 0.25 0";
        string decodeEntries = reverseDevice||partialDecode||reverseStencil ? " /Decode [" + (reverseStencil?"1 0":decodePairs) + "]" : "";
        bool colorKey = colorKeySample || recipe is "color-key" or "color-key-xobject" or "color-key-inline" or "color-key-cmyk-xobject" or "color-key-cmyk-inline";
        int colorKeyMaximum=(1<<precision)-1;
        string colorKeyRanges=gray?$"[{colorKeyMaximum} {colorKeyMaximum}]":cmyk?$"[{colorKeyMaximum} {colorKeyMaximum} 0 0 0 0 0 0]":$"[{colorKeyMaximum} {colorKeyMaximum} 0 0 0 0]";
        if(colorKeySample)
        {
            samples=gray?(precision==16?"FFFF 0000 4000 8000>\n":"FF 40 80 00>\n"):cmyk
                ?precision==16?"FFFF 0000 0000 0000 0000 FFFF 0000 0000 0000 0000 FFFF 0000 0000 0000 0000 FFFF>\n":"FF 00 00 00 00 FF 00 00 00 00 FF 00 00 00 00 FF>\n"
                :precision==16?"FFFF 0000 0000 0000 FFFF 0000 0000 0000 FFFF FFFF FFFF FFFF>\n":"FF0000 00FF00 0000FF FFFFFF>\n";
        }
        if(recipe.Contains("sample-low-",StringComparison.Ordinal))samples=LowBitSamples(precision,cmyk?4:gray?1:3);
        string selectedEntries = rgbEntries + decodeEntries + (mask != 0 ? " /SMask " + Ref(mask)
            : hardMask != 0 ? " /Mask " + Ref(hardMask)
            : colorKey && !recipe.EndsWith("-inline",StringComparison.Ordinal) ? " /Mask " + colorKeyRanges : "");
        if(stencilErasure&&reverseStencil)samples="C0 40>\n";
        int image = Add(Stream(samples, selectedEntries));
        int survivor = recipe is "shared-image" or "shared-pages" or "sample-shared" or "crop-shared" ? image
            : recipe == "softmask-shared" ? Add(Stream(samples, rgbEntries + " /SMask " + Ref(mask)))
            : recipe == "hardmask-shared" ? Add(Stream(samples, rgbEntries + " /Mask " + Ref(hardMask)))
            : Add(Stream("00 40 80 FF>\n",
                "/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceGray /Filter /ASCIIHexDecode"));
        string placement = recipe switch {
            "reflection" => "-40 0 0 40 60 20",
            "shear" or "crop-shear" => "35 10 10 35 15 15",
            "nonuniform" => "60 0 0 20 10 25",
            "boundary" => "20 0 0 20 80 20",
            "negative-origin" => "40 0 0 40 -80 -60",
            "singular" => "0 0 0 40 20 20",
            _ => "40 0 0 40 20 20"
        };
        bool inline = recipe is "inline" or "crop-inline" or "sample-inline" or "sample-cmyk-inline" or "sample-cmyk16-inline" or "sample-cmyk-inline-reverse" or "sample-cmyk16-inline-reverse" or "sample-gray-inline-reverse" or "sample-gray16-inline-reverse" or "sample-rgb-inline-reverse" or "sample-rgb16-inline-reverse" or "stencil-inline" or "color-key-inline" or "color-key-cmyk-inline" or "cmyk-remove-inline" or "form-inline-shared" or "nested-form-inline-shared"
            ||recipe.StartsWith("sample-low-",StringComparison.Ordinal)&&recipe.EndsWith("-inline",StringComparison.Ordinal)
            ||stencilErasure&&recipe.Contains("inline",StringComparison.Ordinal)
            ||colorKeySample&&recipe.EndsWith("-inline",StringComparison.Ordinal)||partialDecode&&recipe.EndsWith("-inline",StringComparison.Ordinal);
        string paint = inline ? "q " + placement
            + " cm BI /W 2 /H 2 /BPC " + precision.ToString(CultureInfo.InvariantCulture) + (stencil ? " /IM true" : " /CS /" + inlineColor) + (colorKey && inline ? " /Mask " + colorKeyRanges : "") + (reverseDevice||partialDecode||reverseStencil ? " /D [" + (reverseStencil?"1 0":decodePairs) + "]" : "") + " /F /AHx ID\n" + samples + "EI Q\n"
            : "q " + placement + " cm /Selected Do Q\n";
        string resources = "<< /XObject << " + (inline ? "" : "/Selected " + Ref(image) + " ")
            + "/Survivor " + Ref(survivor) + " >> >>";
        if (recipe == "form") {
            // This control deliberately omits the child's own resources. The
            // nested image name would have to be inherited from its caller.
            int childForm = Add(Stream(paint, "/Type /XObject /Subtype /Form /BBox [0 0 100 100]"));
            string parentResources = "<< /XObject << /Nested " + Ref(childForm) + " /Selected " + Ref(image) + " >> >>";
            int parentForm = Add(Stream("q /Nested Do Q\n", "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources " + parentResources));
            resources = "<< /XObject << /Form " + Ref(parentForm) + " /Survivor " + Ref(survivor) + " >> >>";
            paint = "q /Form Do Q\n";
        }
        if (recipe is "form-image-shared" or "form-inline-shared") {
            int form = Add(Stream(paint, "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources " + resources));
            resources = "<< /XObject << /Form " + Ref(form) + " /Survivor " + Ref(survivor) + " >> >>";
            paint = "q /Form Do Q\nq 1 0 0 1 100 0 cm /Form Do Q\n";
        }
        if (recipe is "nested-form-image-shared" or "nested-form-inline-shared" or "softmask-remove" or "softmask-remove-shared" or "softmask-remove-shared-mask") {
            if (recipe == "softmask-remove-shared-mask") {
                resources = "<< /XObject << /Selected " + Ref(image) + " /MaskUse " + Ref(mask) + " /Survivor " + Ref(survivor) + " >> >>";
                paint = "q " + placement + " cm /Selected Do Q\nq 20 0 0 20 120 20 cm /MaskUse Do Q\n";
            }
            int childForm = Add(Stream(paint, "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources " + resources));
            string parentResources = "<< /XObject << /Nested " + Ref(childForm) + " >> >>";
            int parentForm = Add(Stream("q /Nested Do Q\n", "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources " + parentResources));
            resources = "<< /XObject << /Form " + Ref(parentForm) + " /Survivor " + Ref(survivor) + " >> >>";
            paint = recipe is "softmask-remove-shared" or "softmask-remove-shared-mask"
                ? "q /Form Do Q\nq 1 0 0 1 100 0 cm /Form Do Q\n"
                : "q /Form Do Q\n";
        }
        string program = "% original selected image program\n" + paint
            + "q 30 0 0 30 150 100 cm /Survivor Do Q\n0.1 0.3 0.7 rg 150 140 50 20 re f\n";
        int content = Add(Stream(program, ""));
        bool twoPages = recipe is "shared-pages" or "independent-pages" or "stencil-erase-shared";
        int secondPage = twoPages ? Add("") : 0;
        int secondImage = recipe == "independent-pages" ? Add(Stream(samples, rgbEntries)) : image;
        int secondContent = twoPages ? Add(Stream("q 40 0 0 40 20 20 cm /Selected Do Q\n", "")) : 0;
        objects[catalog - 1] = "<< /Type /Catalog /Pages " + Ref(tree) + " >>";
        objects[tree - 1] = "<< /Type /Pages /Kids [" + Ref(page) + (twoPages ? " " + Ref(secondPage) : "")
            + "] /Count " + (twoPages ? "2" : "1") + " >>";
        string box = recipe == "negative-origin" ? "/MediaBox [-120 -90 240 180]"
            : recipe == "outside-crop" ? "/MediaBox [0 0 240 180] /CropBox [100 90 240 180]" : "/MediaBox [0 0 240 180]";
        string Page(string resource, int stream) => "<< /Type /Page /Parent " + Ref(tree) + " " + box
            + (recipe == "rotation" ? " /Rotate 90" : "") + " /Resources " + resource + " /Contents " + Ref(stream) + " >>";
        objects[page - 1] = Page(resources, content);
        if (twoPages) objects[secondPage - 1] = Page("<< /XObject << /Selected " + Ref(secondImage) + " >> >>", secondContent);
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int at = 0; at < objects.Count; at++) {
            offsets[at + 1] = text.Length;
            text.Append((at + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(objects[at]).Append("\nendobj\n");
        }
        int xref = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int at = 1; at < offsets.Length; at++) text.Append(offsets[at].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (text.Length > 65536) throw new InvalidOperationException("The original image-removal teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] SquareAppearanceSource(string scenario)
    {
        bool shared = scenario is "square-ap-shared-across-pages" or "square-ap-refuse-shared";
        bool directImage = scenario == "square-ap-direct-image-alias";
        bool rollover = scenario == "square-ap-rollover";
        bool down = scenario == "square-ap-down";
        bool state = scenario == "square-ap-state";
        bool tagged = scenario == "square-ap-tagged-objr";
        bool groupOwner = scenario == "square-ap-group-owner";
        bool patternOwner = scenario == "square-ap-pattern-owner";
        bool otherAppearanceOwner = scenario == "square-ap-other-appearance-owner";
        bool maskedImage = scenario == "square-ap-masked-image";
        bool extraOperators = scenario == "square-ap-extra-operators";
        bool flags = scenario == "square-ap-flags";
        bool contents = scenario == "square-ap-contents";
        bool style = scenario == "square-ap-style";

        var objects = new List<byte[]>();
        int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false"
            + (maskedImage ? " /Mask [0 1 0 1 0 1]" : "") + " /Filter /ASCIIHexDecode", "FF0000>\n");
        string formBody = "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n" + (extraOperators ? "0 0 0 rg\n" : "");
        int form = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>", formBody);
        int group = groupOwner ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 40 40]"
            + " /Group << /S /Transparency /I true /K false /CS /DeviceRGB >>"
            + " /Resources << /XObject << /Appearance " + Ref(form) + " >> >>",
            "q\n1 0 0 1 10 10 cm\n/Appearance Do\nQ\n") : 0;
        int pattern = patternOwner ? AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
            + " /BBox [0 0 24 24] /XStep 24 /YStep 24 /Resources << /XObject << /Appearance " + Ref(form)
            + " >> >>", "q\n/Appearance Do\nQ\n") : 0;

        int contentOne = AddStream("", directImage ? "q\n1 0 0 1 40 40 cm\n/Direct Do\nQ\n"
            : groupOwner ? "q\n1 0 0 1 40 40 cm\n/GroupOwner Do\nQ\n"
            : patternOwner ? "/Pattern cs /Tile scn\n0 0 100 100 re f\n" : "");
        int contentTwo = shared ? AddStream("", "") : 0;
        int structRoot = tagged ? Add("") : 0;
        int structElem = tagged ? Add("") : 0;
        int parentTree = tagged ? Add("") : 0;
        string extras = (rollover ? " /R " + Ref(form) : "") + (down ? " /D " + Ref(form) : "");
        int annotationOne = Add("<< /Type /Annot /Subtype /Square /P " + Ref(pageOne)
            + " /Rect [10 10 34 34] /F " + (flags ? "4" : "0") + " /AP << /N " + Ref(form) + extras + " >>"
            + (state ? " /AS /N" : "") + (contents ? " /Contents (fixed Square contents refusal)" : "")
            + (style ? " /C [0 0 0] /IC [1 1 1] /Border [0 0 1] /BS << /W 1 /S /S >> /BE << /S /S /I 1 >> /RD [1 1 1 1]" : "")
            + (tagged ? " /StructParent 0" : "") + " >>");
        int annotationTwo = shared ? Add("<< /Type /Annot /Subtype /Square /P " + Ref(pageTwo)
            + " /Rect [100 100 124 124] /F 0 /AP << /N " + Ref(form) + " >> >>") : 0;
        int otherAnnotation = otherAppearanceOwner ? Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageOne)
            + " /Rect [50 50 74 74] /F 0 /AP << /N " + Ref(form) + " >> >>") : 0;
        string resourcesOne = directImage ? "<< /XObject << /Direct " + Ref(image) + " >> >>"
            : groupOwner ? "<< /XObject << /GroupOwner " + Ref(group) + " >> >>"
            : patternOwner ? "<< /ColorSpace << /Pattern [/Pattern /DeviceRGB] >> /Pattern << /Tile " + Ref(pattern) + " >> >>" : "<< >>";

        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree)
            + (tagged ? " /StructTreeRoot " + Ref(structRoot) + " /MarkInfo << /Marked true >>" : "") + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + resourcesOne + " /Contents " + Ref(contentOne)
            + " /Annots [" + Ref(annotationOne) + (otherAppearanceOwner ? " " + Ref(otherAnnotation) : "") + "] >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << >> /Contents " + Ref(contentTwo)
            + " /Annots [" + Ref(annotationTwo) + "] >>");
        if (tagged)
        {
            objects[structRoot - 1] = Encoding.ASCII.GetBytes("<< /Type /StructTreeRoot /K [" + Ref(structElem)
                + "] /ParentTree " + Ref(parentTree) + " >>");
            objects[structElem - 1] = Encoding.ASCII.GetBytes("<< /Type /StructElem /S /Annot /P " + Ref(structRoot)
                + " /K << /Type /OBJR /Pg " + Ref(pageOne) + " /Obj " + Ref(annotationOne) + " >> >>");
            objects[parentTree - 1] = Encoding.ASCII.GetBytes("<< /Nums [0 " + Ref(structElem) + "] >>");
        }

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed Square appearance teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] GroupIntrinsicAlphaSource(string scenario)
    {
        using var fixture = typeof(RedactionImageSample).Assembly.GetManifestResourceStream("sample-codec/jp2-rgba-lossless.jp2")
            ?? throw new InvalidOperationException("The fixed I33 JPX RGBA fixture is missing.");
        using var payload = new MemoryStream();
        fixture.CopyTo(payload);
        byte[] jpx = payload.ToArray();
        try
        {
            bool shared = scenario is "group-jpx-alpha-shared-cross-page" or "group-jpx-alpha-refuse-shared";
            bool directAlias = scenario == "group-jpx-alpha-direct-image-alias";
            bool nestedOwner = scenario == "group-jpx-alpha-nested-owner";
            bool appearanceOwner = scenario == "group-jpx-alpha-appearance-owner";
            bool patternOwner = scenario == "group-jpx-alpha-pattern-owner";
            bool softMask = scenario == "group-jpx-alpha-soft-mask";
            bool hardMask = scenario == "group-jpx-alpha-hard-mask";
            bool matte = scenario == "group-jpx-alpha-matte";
            bool combinedMask = softMask || hardMask;

            var objects = new List<byte[]>();
            int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
            int AddStream(string entries, byte[] body)
            {
                using var stream = new MemoryStream();
                byte[] header = Encoding.ASCII.GetBytes("<< /Length " + body.Length.ToString(CultureInfo.InvariantCulture)
                    + " " + entries + " >>\nstream\n");
                stream.Write(header); stream.Write(body); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
                objects.Add(stream.ToArray()); return objects.Count;
            }
            string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

            int catalog = Add("");
            int tree = Add("");
            int pageOne = Add("");
            int pageTwo = shared ? Add("") : 0;
            string maskDictionary = softMask
                ? "/Type /XObject /Subtype /Image /Width 16 /Height 16 /BitsPerComponent 8 /ColorSpace /DeviceGray /Interpolate false /Filter /ASCIIHexDecode"
                : "/Type /XObject /Subtype /Image /Width 16 /Height 16 /ImageMask true /BitsPerComponent 1 /Interpolate false /Filter /ASCIIHexDecode";
            int mask = combinedMask ? AddStream(maskDictionary,
                Encoding.ASCII.GetBytes(softMask ? new string('F', 512) + ">" : new string('F', 64) + ">")) : 0;
            string width = scenario == "group-jpx-alpha-bad-dimensions" ? "0" : "16";
            string dimensionEntries = scenario == "group-jpx-alpha-omitted-dimensions"
                ? " /Width 16" : " /Width " + width + " /Height 16";
            string colorSpace = scenario == "group-jpx-alpha-color-space" ? "/DeviceGray" : "/DeviceRGB";
            string filter = scenario == "group-jpx-alpha-filter" ? "/FlateDecode" : "/JPXDecode";
            string imageRoles = scenario == "group-jpx-alpha-associated" ? " /SMaskInData 2" : " /SMaskInData 1";
            if (softMask) imageRoles += " /SMask " + Ref(mask);
            if (hardMask) imageRoles += " /Mask " + Ref(mask);
            if (matte) imageRoles += " /Matte [0 0 0]";
            int image = AddStream("/Type /XObject /Subtype /Image" + dimensionEntries + " /ColorSpace " + colorSpace
                + imageRoles + " /Filter " + filter, jpx);

            string groupProfile = scenario == "group-jpx-alpha-group-profile" ? "/I false" : "/I true";
            int group = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 20 20]"
                + " /Group << /S /Transparency " + groupProfile + " /K false /CS /DeviceRGB >>"
                + " /Resources << /XObject << /Image " + Ref(image) + " >> >>",
                Encoding.ASCII.GetBytes("q\n20 0 0 20 0 0 cm\n/Image Do\nQ\n"));

            int wrapper = nestedOwner ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 40 40]"
                + " /Resources << /XObject << /Group " + Ref(group) + " >> >>",
                Encoding.ASCII.GetBytes("q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n")) : 0;
            int pattern = patternOwner ? AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
                + " /BBox [0 0 20 20] /XStep 20 /YStep 20 /Resources << /XObject << /Group " + Ref(group)
                + " >> >>", Encoding.ASCII.GetBytes("q\n20 0 0 20 0 0 cm\n/Group Do\nQ\n")) : 0;
            int annotation = appearanceOwner ? Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageOne)
                + " /Rect [10 10 30 30] /F 0 /AP << /N " + Ref(group) + " >> >>") : 0;

            string pageResources = appearanceOwner ? "<< >>"
                : patternOwner ? "<< /Pattern << /Tile " + Ref(pattern) + " >> >>"
                : nestedOwner ? "<< /XObject << /Outer " + Ref(wrapper) + " >> >>"
                : directAlias ? "<< /XObject << /Group " + Ref(group) + " /Image " + Ref(image) + " >> >>"
                : "<< /XObject << /Group " + Ref(group) + " >> >>";
            string pagePaint = appearanceOwner ? ""
                : patternOwner ? "/Pattern cs /Tile scn\n0 0 100 100 re f\n"
                : nestedOwner ? "q\n1 0 0 1 10 10 cm\n/Outer Do\nQ\n"
                : directAlias ? "q\n1 0 0 1 40 40 cm\n/Image Do\nQ\nq\n1 0 0 1 10 10 cm\n/Group Do\nQ\n"
                : scenario == "group-jpx-alpha-transformed" ? "q\n2 0 0 1.5 30 40 cm\n/Group Do\nQ\n"
                : "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n";
            int contentOne = AddStream("", Encoding.ASCII.GetBytes(pagePaint));
            int contentTwo = shared ? AddStream("", Encoding.ASCII.GetBytes("q\n1 0 0 1 100 100 cm\n/Group Do\nQ\n")) : 0;

            objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
            objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
                + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
            objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
                + " /MediaBox [0 0 240 180] /Resources " + pageResources + " /Contents " + Ref(contentOne)
                + (appearanceOwner ? " /Annots [" + Ref(annotation) + "]" : "") + " >>");
            if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
                + " /MediaBox [0 0 240 180] /Resources << /XObject << /Group " + Ref(group)
                + " >> >> /Contents " + Ref(contentTwo) + " >>");

            using var output = new MemoryStream();
            void WriteAscii(string value) => output.Write(Encoding.ASCII.GetBytes(value));
            WriteAscii("%PDF-1.7\n");
            var offsets = new long[objects.Count + 1];
            for (int index = 0; index < objects.Count; index++)
            {
                offsets[index + 1] = output.Position;
                WriteAscii((index + 1).ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
                output.Write(objects[index]);
                WriteAscii("\nendobj\n");
            }
            long xref = output.Position;
            WriteAscii("xref\n0 " + offsets.Length.ToString(CultureInfo.InvariantCulture) + "\n0000000000 65535 f \n");
            for (int index = 1; index < offsets.Length; index++)
                WriteAscii(offsets[index].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            WriteAscii("trailer\n<< /Size " + offsets.Length.ToString(CultureInfo.InvariantCulture) + " /Root " + Ref(catalog)
                + " >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            if (output.Length > 65536) throw new InvalidOperationException("The fixed page-group JPX alpha teaching source exceeds its cap.");
            return output.ToArray();
        }
        finally { Array.Clear(jpx); }
    }

    private static byte[] GroupHardMaskSource(string scenario)
    {
        bool shared = scenario is "group-hardmask-shared-cross-page" or "group-hardmask-refuse-shared";
        bool independentMask = scenario == "group-hardmask-independent-mask";
        bool secondParent = scenario == "group-hardmask-second-parent";
        bool softMask = scenario == "group-hardmask-soft-mask";
        bool matte = scenario is "group-hardmask-matte" or "group-hardmask-soft-mask";
        bool appearanceOwner = scenario == "group-hardmask-appearance-owner";
        bool patternOwner = scenario == "group-hardmask-pattern-owner";
        bool formOwner = scenario == "group-hardmask-form-owner";

        var objects = new List<byte[]>();
        int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        int mask = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ImageMask true"
            + " /BitsPerComponent 1 /Interpolate false /Filter /ASCIIHexDecode", "80>\n");
        string additionalRole = (softMask ? " /SMask " + Ref(mask) : "") + (matte ? " /Matte [1 0 0]" : "");
        int parent = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Mask " + Ref(mask)
            + additionalRole + " /Filter /ASCIIHexDecode", "FF0000>\n");
        int secondParentImage = secondParent ? AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Mask " + Ref(mask)
            + " /Filter /ASCIIHexDecode", "00FF00>\n") : 0;
        string groupResources = "/XObject << /Parent " + Ref(parent) + " /Mask " + Ref(mask) + " >>";
        int group = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 20 20]"
            + " /Group << /S /Transparency /I true /K false /CS /DeviceRGB >> /Resources << " + groupResources + " >>",
            "q\n20 0 0 20 0 0 cm\n/Parent Do\nQ\n");
        int wrapper = formOwner ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 40 40]"
            + " /Resources << /XObject << /Group " + Ref(group) + " >> >>", "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n") : 0;
        int pattern = patternOwner ? AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
            + " /BBox [0 0 20 20] /XStep 20 /YStep 20 /Resources << /XObject << /Group " + Ref(group)
            + " >> >>", "q\n20 0 0 20 0 0 cm\n/Group Do\nQ\n") : 0;
        string pageResources = appearanceOwner ? ""
            : formOwner ? "/XObject << /Outer " + Ref(wrapper) + " >>"
            : patternOwner ? "/Pattern << /Tile " + Ref(pattern) + " >>"
            : independentMask ? "/XObject << /Group " + Ref(group) + " /MaskUse " + Ref(mask) + " >>"
            : secondParent ? "/XObject << /Group " + Ref(group) + " /ParentUse " + Ref(secondParentImage) + " >>"
            : "/XObject << /Group " + Ref(group) + " >>";
        int contentOne = AddStream("", appearanceOwner ? "" : patternOwner ? "/Pattern cs /Tile scn\n0 0 100 100 re f\n"
            : formOwner ? "q\n1 0 0 1 10 10 cm\n/Outer Do\nQ\n"
            : independentMask ? "q\n1 0 0 1 40 40 cm\n/MaskUse Do\nQ\nq\n1 0 0 1 10 10 cm\n/Group Do\nQ\n"
            : secondParent ? "q\n1 0 0 1 40 40 cm\n/ParentUse Do\nQ\nq\n1 0 0 1 10 10 cm\n/Group Do\nQ\n"
            : scenario == "group-hardmask-transformed" ? "q\n2 0 0 1.5 30 40 cm\n/Group Do\nQ\n"
            : "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n");
        int contentTwo = shared ? AddStream("", "q\n1 0 0 1 100 100 cm\n/Group Do\nQ\n") : 0;
        int annotation = appearanceOwner ? Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageOne)
            + " /Rect [10 10 30 30] /F 0 /AP << /N " + Ref(group) + " >> >>") : 0;
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << " + pageResources + " >> /Contents " + Ref(contentOne)
            + (appearanceOwner ? " /Annots [" + Ref(annotation) + "]" : "") + " >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << /XObject << /Group " + Ref(group) + " >> >> /Contents " + Ref(contentTwo) + " >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed page-group hard-mask teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] GroupSoftMaskSource(string scenario)
    {
        bool shared = scenario is "group-softmask-shared-cross-page" or "group-softmask-refuse-shared";
        bool independentMask = scenario == "group-softmask-independent-mask";
        bool secondParent = scenario == "group-softmask-second-parent";
        bool matte = scenario == "group-softmask-matte";
        bool combinedMasks = scenario == "group-softmask-combined-mask";
        bool formOwner = scenario == "group-softmask-non-page-group-owner";
        bool patternOwner = scenario == "group-softmask-pattern-owner";
        bool maskAlias = scenario == "group-softmask-mask-alias";

        var objects = new List<byte[]>();
        int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        int mask = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceGray /Decode [0 1] /Interpolate false /Filter /ASCIIHexDecode", "80>\n");
        string extraMask = combinedMasks ? " /Mask [0 1 0 1 0 1]" : "";
        string matteEntry = matte ? " /Matte [1 0 0]" : "";
        int parent = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /SMask " + Ref(mask)
            + matteEntry + extraMask + " /Filter /ASCIIHexDecode", "FF0000>\n");
        int secondParentImage = secondParent ? AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /SMask " + Ref(mask)
            + " /Filter /ASCIIHexDecode", "00FF00>\n") : 0;

        string groupResources = "/XObject << /Parent " + Ref(parent) + " /Mask " + Ref(mask) + " >>";
        string groupEntries = "/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 20 20]"
            + " /Group << /S /Transparency /I true /K false /CS /DeviceRGB >> /Resources << " + groupResources + " >>";
        int group = AddStream(groupEntries, "q\n20 0 0 20 0 0 cm\n/Parent Do\nQ\n");
        int wrapper = formOwner ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 40 40]"
            + " /Resources << /XObject << /Group " + Ref(group) + " >> >>", "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n") : 0;
        int pattern = patternOwner ? AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
            + " /BBox [0 0 20 20] /XStep 20 /YStep 20 /Resources << /XObject << /Group " + Ref(group)
            + " >> >>", "q\n20 0 0 20 0 0 cm\n/Group Do\nQ\n") : 0;

        string pageResources;
        if (independentMask)
            pageResources = "/XObject << /Group " + Ref(group) + " /MaskUse " + Ref(mask) + " >>";
        else if (secondParent)
            pageResources = "/XObject << /Group " + Ref(group) + " /ParentUse " + Ref(secondParentImage) + " >>";
        else if (maskAlias)
            pageResources = "/XObject << /Group " + Ref(group) + " /MaskAlias " + Ref(mask) + " >>";
        else if (formOwner)
            pageResources = "/XObject << /Outer " + Ref(wrapper) + " >>";
        else if (patternOwner)
            pageResources = "/Pattern << /Tile " + Ref(pattern) + " >>";
        else pageResources = "/XObject << /Group " + Ref(group) + " >>";

        string GroupPaint(int pageIndex)
        {
            if (patternOwner) return "/Pattern cs /Tile scn\n0 0 100 100 re f\n";
            if (formOwner) return "q\n1 0 0 1 10 10 cm\n/Outer Do\nQ\n";
            if (independentMask) return "q\n1 0 0 1 40 40 cm\n/MaskUse Do\nQ\nq\n1 0 0 1 10 10 cm\n/Group Do\nQ\n";
            if (secondParent) return "q\n1 0 0 1 40 40 cm\n/ParentUse Do\nQ\nq\n1 0 0 1 10 10 cm\n/Group Do\nQ\n";
            if (shared) return pageIndex == 0 ? "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n"
                : "q\n1 0 0 1 100 100 cm\n/Group Do\nQ\n";
            if (scenario == "group-softmask-transformed") return "q\n2 0 0 1.5 30 40 cm\n/Group Do\nQ\n";
            return "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n";
        }
        int contentOne = AddStream("", GroupPaint(0));
        int contentTwo = shared ? AddStream("", GroupPaint(1)) : 0;
        if (maskAlias) pageResources = "/XObject << /Group " + Ref(group) + " /MaskAlias " + Ref(mask) + " >>";
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << " + pageResources + " >> /Contents " + Ref(contentOne) + " >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << /XObject << /Group " + Ref(group) + " >> >> /Contents " + Ref(contentTwo) + " >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed page-group soft-mask teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] WidgetGroupAppearanceSource(string scenario)
    {
        bool shared = scenario is "widget-group-ap-shared-across-pages" or "widget-group-ap-refuse-shared";
        bool maskedImage = scenario == "widget-group-ap-masked-image";
        bool rollover = scenario == "widget-group-ap-rollover-refusal";
        bool down = scenario == "widget-group-ap-down-refusal";
        bool appearanceState = scenario == "widget-group-ap-as-refusal";
        bool stateDictionary = scenario == "widget-group-ap-state-dictionary-refusal";
        bool extraContent = scenario == "widget-group-ap-extra-content-refusal";
        bool nonIsolated = scenario == "widget-group-ap-non-isolated-refusal";
        bool knockout = scenario == "widget-group-ap-knockout-refusal";
        bool directAlias = scenario == "widget-group-ap-direct-image-alias";
        bool needAppearances = scenario == "widget-group-ap-need-appearances";
        bool action = scenario == "widget-group-ap-action";
        bool taggedObjr = scenario == "widget-group-ap-tagged-objr";
        bool transformed = scenario == "widget-group-ap-transform-refusal";
        bool mismatchedRect = scenario == "widget-group-ap-rect-refusal";

        var objects = new List<byte[]>();
        int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        string mask = maskedImage ? " /Mask [0 1 0 1 0 1]" : "";
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false" + mask
            + " /Filter /ASCIIHexDecode", "FF0000>\n");
        string group = "/Group << /S /Transparency /I " + (nonIsolated ? "false" : "true")
            + " /K " + (knockout ? "true" : "false") + " /CS /DeviceRGB >>";
        string formMatrix = transformed ? " /Matrix [0 1 -1 0 0 0]" : "";
        string formBody = "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n";
        if (extraContent) formBody += "0 0 0 rg\n0 0 1 1 re f\n";
        int form = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
            + formMatrix + " " + group + " /Resources << /XObject << /Image " + Ref(image) + " >> >>", formBody);
        int pageContentOne = AddStream("", directAlias ? "q\n1 0 0 1 50 50 cm\n/DirectImage Do\nQ\nq\n1 0 0 1 80 50 cm\n/DirectGroup Do\nQ\n" : "");
        int pageContentTwo = shared ? AddStream("", "") : 0;
        string normal = stateDictionary ? "<< /N << /Off " + Ref(form) + " /On " + Ref(form) + " >> >>"
            : "<< /N " + Ref(form) + (rollover ? " /R " + Ref(form) : "") + (down ? " /D " + Ref(form) : "") + " >>";
        string rectangle = mismatchedRect ? "[10 10 40 34]" : "[10 10 34 34]";
        string extras = (appearanceState ? " /AS /Off" : "")
            + (action ? " /A << /S /JavaScript /JS (0) >> /AA << /U << /S /JavaScript /JS (0) >> >>" : "");
        int widgetOne = Add("<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (GroupAppearanceButton)"
            + " /P " + Ref(pageOne) + " /Rect " + rectangle + " /F 0 /AP " + normal + extras + " >>");
        int widgetTwo = shared ? Add("<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (SecondGroupButton)"
            + " /P " + Ref(pageTwo) + " /Rect [100 100 124 124] /F 0 /AP << /N " + Ref(form) + " >> >>") : 0;
        int acroForm = Add("<< /Fields [" + Ref(widgetOne) + (shared ? " " + Ref(widgetTwo) : "") + "]"
            + (needAppearances ? " /NeedAppearances true" : " /NeedAppearances false") + " >>");
        int structure = taggedObjr ? Add("") : 0;
        int structureElement = taggedObjr ? Add("") : 0;
        if (taggedObjr)
        {
            objects[structure - 1] = Encoding.ASCII.GetBytes("<< /Type /StructTreeRoot /K [" + Ref(structureElement)
                + "] /ParentTree << /Nums [] >> /ParentTreeNextKey 0 >>");
            objects[structureElement - 1] = Encoding.ASCII.GetBytes("<< /Type /StructElem /S /Form /P " + Ref(structure)
                + " /Pg " + Ref(pageOne) + " /K << /Type /OBJR /Pg " + Ref(pageOne) + " /Obj " + Ref(widgetOne) + " >> >>");
        }
        string aliases = directAlias ? " /XObject << /DirectImage " + Ref(image) + " /DirectGroup " + Ref(form) + " >>" : "";
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " /AcroForm " + Ref(acroForm)
            + (taggedObjr ? " /MarkInfo << /Marked true >> /StructTreeRoot " + Ref(structure) : "") + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources <<" + aliases + " >> /Contents " + Ref(pageContentOne)
            + " /Annots [" + Ref(widgetOne) + "] >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << >> /Contents " + Ref(pageContentTwo)
            + " /Annots [" + Ref(widgetTwo) + "] >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed pushbutton group-appearance teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] CheckboxWidgetAppearanceSource(string scenario)
    {
        bool sharedForm = scenario is "checkbox-ap-shared-state-form" or "checkbox-ap-refuse-shared";
        bool sharedImage = scenario == "checkbox-ap-shared-image";
        bool extraState = scenario == "checkbox-ap-extra-state-key";
        bool mismatch = scenario == "checkbox-ap-as-v-mismatch";
        bool invalidAs = scenario == "checkbox-ap-invalid-as";
        bool invalidV = scenario == "checkbox-ap-invalid-v";
        bool invalidDv = scenario == "checkbox-ap-invalid-dv";
        bool rollover = scenario == "checkbox-ap-rollover";
        bool down = scenario == "checkbox-ap-down";
        bool action = scenario == "checkbox-ap-action";
        bool needAppearances = scenario == "checkbox-ap-need-appearances";
        bool multipleWidgets = scenario == "checkbox-ap-multiple-widgets";
        bool taggedObjr = scenario == "checkbox-ap-tagged-objr";
        bool directImageAlias = scenario == "checkbox-ap-direct-image-alias";
        bool otherResourceAlias = scenario == "checkbox-ap-other-resource-alias";
        bool shared = sharedForm || sharedImage;

        var objects = new List<byte[]>();
        int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Filter /ASCIIHexDecode", "FF0000>\n");
        int imageForOn = sharedImage ? image : AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Filter /ASCIIHexDecode", "00FF00>\n");

        int EmptyForm() => AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24] /Resources << >>", "");
        int ImageForm(int sourceImage) => AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
            + " /Resources << /XObject << /Image " + Ref(sourceImage) + " >> >>", "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n");

        bool offImage = scenario is not ("checkbox-ap-on-state-image" or "checkbox-ap-inactive-state-image");
        bool onImage = scenario is not ("checkbox-ap-off-state-image" or "checkbox-ap-blank-state-preserved");
        int offForm = offImage ? ImageForm(image) : EmptyForm();
        int onForm = sharedForm ? offForm : onImage ? ImageForm(imageForOn) : EmptyForm();
        string stateMap = "<< /Off " + Ref(offForm) + " /Active " + Ref(onForm)
            + (extraState ? " /Other " + Ref(ImageForm(imageForOn)) : "") + " >>";
        string normal = "<< /N " + stateMap + " >>";

        string asValue = scenario == "checkbox-ap-on-state-image" || scenario == "checkbox-ap-shared-image" ? "/Active" : "/Off";
        string fieldValue = asValue;
        if (mismatch) asValue = "/Active";
        if (invalidAs) asValue = "/Outside";
        if (invalidV) fieldValue = "/Outside";
        string defaultValue = invalidDv ? " /DV /Outside" : "";
        string actionEntries = action ? " /A << /S /JavaScript /JS (0) >> /AA << /U << /S /JavaScript /JS (0) >> >>" : "";
        string widgetBase = "/Type /Annot /Subtype /Widget /FT /Btn /Ff 0 /T (CheckboxTeachingField)"
            + " /P " + Ref(pageOne) + " /Rect [10 10 34 34] /F 0 /AP " + normal
            + " /AS " + asValue + " /V " + fieldValue + defaultValue
            + (rollover ? " /R " + Ref(onForm) : "") + (down ? " /D " + Ref(onForm) : "") + actionEntries;
        int widgetOne = Add("<< " + widgetBase + " >>");
        int widgetTwo = multipleWidgets ? Add("<< /Type /Annot /Subtype /Widget /P " + Ref(pageOne)
            + " /Rect [50 10 74 34] /F 0 /AP " + normal + " /AS /Off /V /Off >>") : shared ? Add("<< " + widgetBase.Replace(Ref(pageOne), Ref(pageTwo), StringComparison.Ordinal)
                .Replace("/Rect [10 10 34 34]", "/Rect [100 100 124 124]", StringComparison.Ordinal) + " >>") : 0;
        int fieldsRoot = multipleWidgets ? Add("<< /FT /Btn /Ff 0 /T (CheckboxGroup) /Kids [" + Ref(widgetOne) + " " + Ref(widgetTwo) + "] >>") : widgetOne;
        if (multipleWidgets)
        {
            objects[widgetOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Annot /Subtype /Widget /Parent " + Ref(fieldsRoot)
                + " /P " + Ref(pageOne) + " /Rect [10 10 34 34] /F 0 /AP " + normal + " /AS /Off /V /Off >>");
            objects[widgetTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Annot /Subtype /Widget /Parent " + Ref(fieldsRoot)
                + " /P " + Ref(pageOne) + " /Rect [50 10 74 34] /F 0 /AP " + normal + " /AS /Off /V /Off >>");
        }
        int acroForm = Add("<< /Fields [" + Ref(fieldsRoot) + (shared ? " " + Ref(widgetTwo) : "") + "]"
            + (needAppearances ? " /NeedAppearances true" : " /NeedAppearances false") + " >>");
        int pageContentOne = AddStream("", directImageAlias ? "q\n1 0 0 1 50 50 cm\n/Direct Do\nQ\n" : "");
        int pageContentTwo = shared ? AddStream("", "") : 0;
        int otherForm = otherResourceAlias ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1 1]"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>", "") : 0;
        string pageResources = directImageAlias ? "/XObject << /Direct " + Ref(image) + " >>"
            : otherResourceAlias ? "/XObject << /Unused " + Ref(otherForm) + " >>" : "";
        int structure = taggedObjr ? Add("") : 0;
        int structureElement = taggedObjr ? Add("") : 0;
        if (taggedObjr)
        {
            objects[structure - 1] = Encoding.ASCII.GetBytes("<< /Type /StructTreeRoot /K [" + Ref(structureElement)
                + "] /ParentTree << /Nums [] >> /ParentTreeNextKey 0 >>");
            objects[structureElement - 1] = Encoding.ASCII.GetBytes("<< /Type /StructElem /S /Form /P " + Ref(structure)
                + " /Pg " + Ref(pageOne) + " /K << /Type /OBJR /Pg " + Ref(pageOne) + " /Obj " + Ref(widgetOne) + " >> >>");
        }
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " /AcroForm " + Ref(acroForm)
            + (taggedObjr ? " /MarkInfo << /Marked true >> /StructTreeRoot " + Ref(structure) : "") + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << " + pageResources + " >> /Contents " + Ref(pageContentOne)
            + " /Annots [" + Ref(widgetOne) + (multipleWidgets ? " " + Ref(widgetTwo) : "") + "] >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << >> /Contents " + Ref(pageContentTwo)
            + " /Annots [" + Ref(widgetTwo) + "] >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed checkbox Widget-appearance teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] PatternGroupSource(string scenario)
    {
        bool crossPage = scenario == "pattern-group-cross-page";
        bool multiplePaints = scenario == "pattern-group-multiple-paints";
        bool transformed = scenario == "pattern-group-transformed-cell";
        bool directImageAlias = scenario == "pattern-group-direct-image-alias";
        bool directGroupAlias = scenario == "pattern-group-direct-group-alias";
        bool extraCellContent = scenario == "pattern-group-extra-cell-content";
        bool extraGroupContent = scenario == "pattern-group-extra-group-content";
        bool nonIsolated = scenario == "pattern-group-non-isolated";
        bool knockout = scenario == "pattern-group-knockout";
        bool maskedImage = scenario == "pattern-group-masked-image";
        bool nonPageOwner = scenario == "pattern-group-non-page-owner";
        var objects = new List<byte[]>();
        int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = crossPage ? Add("") : 0;
        string maskEntry = maskedImage ? " /Mask [0 1 0 1 0 1]" : "";
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false"
            + maskEntry + " /Filter /ASCIIHexDecode", "FF0000>\n");
        string groupContent = "q\n1 0 0 1 0 0 cm\n/Image Do\nQ\n";
        if (extraGroupContent) groupContent += "0 0 0 rg\n0 0 0.25 0.25 re f\n";
        string groupEntries = "/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1 1]"
            + " /Group << /S /Transparency /I " + (nonIsolated ? "false" : "true")
            + " /K " + (knockout ? "true" : "false") + " /CS /DeviceRGB >>"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>";
        int group = AddStream(groupEntries, groupContent);
        int cellResources = Add("<< /XObject << /Group " + Ref(group) + " >> >>");
        string cellContent = transformed ? "q\n0 1 -1 0 1 0 cm\n/Group Do\nQ\n"
            : "q\n1 0 0 1 0 0 cm\n/Group Do\nQ\n";
        if (extraCellContent) cellContent += "0 0 0 rg\n0 0 0.1 0.1 re f\n";
        int pattern = AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
            + " /BBox [0 0 1 1] /XStep 1 /YStep 1 /Matrix [1 0 0 1 0 0] /Resources " + Ref(cellResources), cellContent);
        int outer = nonPageOwner ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 80 80]"
            + " /Resources << /Pattern << /Tile " + Ref(pattern) + " >> >>",
            "/Pattern cs /Tile scn\n0 0 10 10 re f\n") : 0;
        int patternResources = Add("<< /Tile " + Ref(pattern) + " >>");
        int xobjects = directImageAlias || directGroupAlias
            ? Add("<< " + (directImageAlias ? "/DirectImage " + Ref(image) + " " : "")
                + (directGroupAlias ? "/DirectGroup " + Ref(group) + " " : "") + ">>") : 0;
        string pageResources = nonPageOwner ? "<< /XObject << /Outer " + Ref(outer) + " >> >>"
            : "<< /Pattern " + Ref(patternResources) + (xobjects == 0 ? "" : " /XObject " + Ref(xobjects)) + " >>";
        string PageContent(int pageIndex)
        {
            if (nonPageOwner) return "q\n1 0 0 1 10 10 cm\n/Outer Do\nQ\n";
            var content = new StringBuilder();
            if (directImageAlias) content.Append("q\n1 0 0 1 50 50 cm\n/DirectImage Do\nQ\n");
            if (directGroupAlias) content.Append("q\n1 0 0 1 60 60 cm\n/DirectGroup Do\nQ\n");
            content.Append("/Pattern cs /Tile scn\n");
            if (crossPage)
                content.Append(pageIndex == 0 ? "0 0 10 10 re f\n" : "40 40 10 10 re f\n");
            else if (multiplePaints)
                content.Append("0 0 10 10 re f\n20 20 10 10 re f\n");
            else content.Append("0 0 10 10 re f\n");
            return content.ToString();
        }

        int contentOne = AddStream("", PageContent(0));
        int contentTwo = crossPage ? AddStream("", PageContent(1)) : 0;
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (crossPage ? " " + Ref(pageTwo) : "") + "] /Count " + (crossPage ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + pageResources + " /Contents " + Ref(contentOne) + " >>");
        if (crossPage) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + pageResources + " /Contents " + Ref(contentTwo) + " >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root ").Append(Ref(catalog)).Append(" >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed pattern-group teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] GroupImageSource(string scenario)
    {
        bool shared = scenario == "group-image-shared-cross-page";
        bool nonIsolated = scenario == "group-image-non-isolated";
        bool knockout = scenario == "group-image-knockout";
        bool extraContent = scenario == "group-image-extra-content";
        bool nestedOwner = scenario == "group-image-nested-owner";
        bool appearanceOwner = scenario == "group-image-appearance-owner";
        bool patternOwner = scenario == "group-image-pattern-owner";
        bool maskedImage = scenario == "group-image-masked-image";
        var objects = new List<byte[]>();
        int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        string maskEntry = maskedImage ? " /Mask [0 1 0 1 0 1]" : "";
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false"
            + maskEntry + " /Filter /ASCIIHexDecode", "FF0000>\n");
        string groupContent = "q\n20 0 0 20 0 0 cm\n/Image Do\nQ\n";
        if (extraContent) groupContent += "0 0 0 rg\n0 0 1 1 re f\n";
        string groupDictionary = "/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 20 20]"
            + " /Group << /S /Transparency /I " + (nonIsolated ? "false" : "true")
            + " /K " + (knockout ? "true" : "false") + " /CS /DeviceRGB >>"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>";
        int group = AddStream(groupDictionary, groupContent);

        int outer = 0, pattern = 0, annotation = 0;
        if (nestedOwner)
            outer = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 80 80]"
                + " /Resources << /XObject << /Group " + Ref(group) + " >> >>", "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n");
        if (patternOwner)
            pattern = AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
                + " /BBox [0 0 20 20] /XStep 20 /YStep 20 /Resources << /XObject << /Group " + Ref(group)
                + " >> >>", "q\n20 0 0 20 0 0 cm\n/Group Do\nQ\n");
        if (appearanceOwner)
            annotation = Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageOne)
                + " /Rect [10 10 30 30] /F 0 /AP << /N " + Ref(group) + " >> >>");

        string pageResources = nestedOwner ? "<< /XObject << /Outer " + Ref(outer) + " >> >>"
            : patternOwner ? "<< /Pattern << /Tile " + Ref(pattern) + " >> >>"
            : appearanceOwner ? "<< >>" : "<< /XObject << /Group " + Ref(group) + " >> >>";
        string PageContent(int pageIndex)
        {
            if (patternOwner) return "/Pattern cs /Tile scn\n0 0 100 100 re f\n";
            if (appearanceOwner) return "";
            if (nestedOwner) return "q\n1 0 0 1 10 10 cm\n/Outer Do\nQ\n";
            if (shared)
                return pageIndex == 0
                    ? "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\nq\n1 0 0 1 50 10 cm\n/Group Do\nQ\n"
                    : "q\n1 0 0 1 100 100 cm\n/Group Do\nQ\n";
            if (scenario == "group-image-transformed") return "q\n2 0 0 1.5 30 40 cm\n/Group Do\nQ\n";
            return "q\n1 0 0 1 10 10 cm\n/Group Do\nQ\n";
        }

        int contentOne = AddStream("", PageContent(0));
        int contentTwo = shared ? AddStream("", PageContent(1)) : 0;
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + pageResources + " /Contents " + Ref(contentOne)
            + (appearanceOwner ? " /Annots [" + Ref(annotation) + "]" : "") + " >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + pageResources + " /Contents " + Ref(contentTwo) + " >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root ").Append(Ref(catalog)).Append(" >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed transparency-group teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] StampAppearanceSource(string scenario)
    {
        bool shared = scenario == "stamp-ap-shared-across-pages";
        bool directImage = scenario == "stamp-ap-direct-image";
        bool rollover = scenario == "stamp-ap-rollover";
        bool down = scenario == "stamp-ap-down";
        bool stateDictionary = scenario == "stamp-ap-state-dictionary";
        bool semanticOwner = scenario == "stamp-ap-semantic-owner";
        var objects = new List<byte[]>();
        int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Filter /ASCIIHexDecode", "FF0000>\n");
        string formBody = "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n";
        int form = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>", formBody);
        int contentOne = AddStream("", directImage ? "q 1 0 0 1 50 50 cm /Direct Do Q\n" : "");
        int contentTwo = shared ? AddStream("", "") : 0;
        string ap = stateDictionary ? "<< /N << /Default " + Ref(form) + " /On " + Ref(form) + " >> >>"
            : "<< /N " + Ref(form) + (rollover ? " /R " + Ref(form) : "") + (down ? " /D " + Ref(form) : "") + " >>";
        int annotationOne = Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageOne)
            + " /Rect [10 10 34 34] /F 0 /AP " + ap + (semanticOwner ? " /StructParent 0" : "") + " >>");
        int annotationTwo = shared ? Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageTwo)
            + " /Rect [100 100 124 124] /F 0 /AP << /N " + Ref(form) + " >> >>") : 0;
        string pageResources = directImage ? "<< /XObject << /Direct " + Ref(image) + " >> >>" : "<< >>";
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + pageResources + " /Contents " + Ref(contentOne)
            + " /Annots [" + Ref(annotationOne) + "] >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << >> /Contents " + Ref(contentTwo)
            + " /Annots [" + Ref(annotationTwo) + "] >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root ").Append(Ref(catalog)).Append(" >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed Stamp appearance teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] StampAppearanceGroupSource(string scenario)
    {
        bool shared = scenario is "stamp-group-ap-shared-across-pages" or "stamp-group-ap-refuse-shared";
        bool directImage = scenario == "stamp-group-ap-direct-image-alias";
        bool rollover = scenario == "stamp-group-ap-rollover-refusal";
        bool down = scenario == "stamp-group-ap-down-refusal";
        bool stateDictionary = scenario == "stamp-group-ap-state-dictionary-refusal";
        bool semanticOwner = scenario == "stamp-group-ap-semantic-owner-refusal";
        bool extraContent = scenario == "stamp-group-ap-extra-content-refusal";
        bool nonIsolated = scenario == "stamp-group-ap-non-isolated-refusal";
        bool knockout = scenario == "stamp-group-ap-knockout-refusal";
        bool maskedImage = scenario == "stamp-group-ap-masked-image-refusal";
        bool transformed = scenario == "stamp-group-ap-transform-refusal";
        bool mismatchedRect = scenario == "stamp-group-ap-rect-refusal";
        bool formProfile = scenario == "stamp-group-ap-form-profile-refusal";
        bool groupProfile = scenario == "stamp-group-ap-group-profile-refusal";

        var objects = new List<byte[]>();
        int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        string maskEntry = maskedImage ? " /Mask [0 1 0 1 0 1]" : "";
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false"
            + maskEntry + " /Filter /ASCIIHexDecode", "FF0000>\n");
        string group = "/Group << /S /Transparency /I " + (nonIsolated ? "false" : "true")
            + " /K " + (knockout ? "true" : "false") + " /CS /" + (groupProfile ? "DeviceCMYK" : "DeviceRGB") + " >>";
        string formBody = "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n";
        if (extraContent) formBody += "0 0 0 rg\n0 0 1 1 re f\n";
        string formEntries = "/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
            + (transformed ? " /Matrix [1 0 0 1 1 0]" : "")
            + " " + group + " /Resources << /XObject << /Image " + Ref(image)
            + (formProfile ? " /Other null" : "") + " >> >>";
        int form = AddStream(formEntries, formBody);
        int pageContent = AddStream("", directImage ? "q\n1 0 0 1 50 50 cm\n/Direct Do\nQ\n" : "");
        int secondContent = shared ? AddStream("", "") : 0;
        string normalAppearance = stateDictionary
            ? "<< /N << /Default " + Ref(form) + " /On " + Ref(form) + " >> >>"
            : "<< /N " + Ref(form) + (rollover ? " /R " + Ref(form) : "") + (down ? " /D " + Ref(form) : "") + " >>";
        string rect = mismatchedRect ? "[10 10 40 34]" : "[10 10 34 34]";
        int annotationOne = Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageOne)
            + " /Rect " + rect + " /F 0 /AP " + normalAppearance + (semanticOwner ? " /StructParent 0" : "") + " >>");
        int annotationTwo = shared ? Add("<< /Type /Annot /Subtype /Stamp /P " + Ref(pageTwo)
            + " /Rect [100 100 124 124] /F 0 /AP << /N " + Ref(form) + " >> >>") : 0;
        string resourcesOne = directImage ? "<< /XObject << /Direct " + Ref(image) + " >> >>" : "<< >>";
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + resourcesOne + " /Contents " + Ref(pageContent)
            + " /Annots [" + Ref(annotationOne) + "] >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << >> /Contents " + Ref(secondContent)
            + " /Annots [" + Ref(annotationTwo) + "] >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed Stamp-group appearance teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] WidgetAppearanceSource(string scenario)
    {
        bool sharedForm = scenario is "widget-ap-shared-form" or "widget-ap-refuse-shared";
        bool sharedImage = scenario == "widget-ap-shared-image";
        bool stateMap = scenario == "widget-ap-state-map";
        bool rollover = scenario == "widget-ap-rollover";
        bool down = scenario == "widget-ap-down";
        bool appearanceState = scenario == "widget-ap-as";
        bool value = scenario == "widget-ap-value";
        bool defaultValue = scenario == "widget-ap-default-value";
        bool hierarchy = scenario == "widget-ap-hierarchy";
        bool multipleWidgets = scenario == "widget-ap-multiple-widgets";
        bool needAppearances = scenario == "widget-ap-need-appearances";
        bool mkIcon = scenario == "widget-ap-mk-icon";
        bool action = scenario == "widget-ap-action";
        bool taggedObjr = scenario == "widget-ap-tagged-objr";
        bool directImageAlias = scenario == "widget-ap-direct-image-alias";
        bool otherResourceAlias = scenario == "widget-ap-other-resource-alias";
        bool shared = sharedForm || sharedImage;
        var objects = new List<byte[]>();
        int Add(string text) { objects.Add(Encoding.ASCII.GetBytes(text)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = shared ? Add("") : 0;
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Filter /ASCIIHexDecode", "FF0000>\n");
        int imageTwo = sharedImage ? image : 0;
        int formOne = AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>", "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n");
        int formTwo = sharedForm ? formOne : sharedImage
            ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24]"
                + " /Resources << /XObject << /Image " + Ref(imageTwo) + " >> >>", "q\n24 0 0 24 0 0 cm\n/Image Do\nQ\n") : 0;
        int rootField = 0;
        int widgetOne;
        int widgetTwo = 0;
        string normalAppearance = stateMap ? "<< /N << /Off " + Ref(formOne) + " /On " + Ref(formOne) + " >> >>"
            : "<< /N " + Ref(formOne) + (rollover ? " /R " + Ref(formOne) : "")
                + (down ? " /D " + Ref(formOne) : "") + " >>";
        string widgetExtra = (appearanceState ? " /AS /On" : "")
            + (value ? " /V /On" : "") + (defaultValue ? " /DV /Off" : "")
            + (mkIcon ? " /MK << /I " + Ref(image) + " >>" : "")
            + (action ? " /A << /S /JavaScript /JS (0) >> /AA << /U << /S /JavaScript /JS (0) >> >>" : "");
        if (hierarchy || multipleWidgets)
        {
            rootField = Add("");
            widgetOne = Add("");
            if (multipleWidgets) widgetTwo = Add("");
            string childRefs = multipleWidgets ? "[" + Ref(widgetOne) + " " + Ref(widgetTwo) + "]" : "[" + Ref(widgetOne) + "]";
            objects[rootField - 1] = Encoding.ASCII.GetBytes("<< /FT /Btn /Ff 65536 /T (TeachingRoot) /Kids " + childRefs + " >>");
            objects[widgetOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Annot /Subtype /Widget /Parent " + Ref(rootField)
                + " /P " + Ref(pageOne) + " /Rect [10 10 34 34] /F 0 /AP " + normalAppearance + " >>");
            if (multipleWidgets) objects[widgetTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Annot /Subtype /Widget /Parent "
                + Ref(rootField) + " /P " + Ref(pageOne) + " /Rect [50 10 74 34] /F 0 /AP << /N " + Ref(formOne) + " >> >>");
        }
        else
        {
            widgetOne = Add("<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (TeachingButton)"
                + " /P " + Ref(pageOne) + " /Rect [10 10 34 34] /F 0 /AP " + normalAppearance + widgetExtra + " >>");
            if (shared) widgetTwo = Add("<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (SecondButton)"
                + " /P " + Ref(pageTwo) + " /Rect [100 100 124 124] /F 0 /AP << /N " + Ref(formTwo) + " >> >>");
        }
        int acroForm = Add("<< /Fields [" + Ref(rootField != 0 ? rootField : widgetOne)
            + (shared ? " " + Ref(widgetTwo) : "") + "]" + (needAppearances ? " /NeedAppearances true" : " /NeedAppearances false") + " >>");
        int pageContentOne = AddStream("", directImageAlias ? "q\n1 0 0 1 50 50 cm\n/Direct Do\nQ\n" : "");
        int pageContentTwo = shared ? AddStream("", "") : 0;
        int otherForm = otherResourceAlias ? AddStream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1 1]"
            + " /Resources << /XObject << /Image " + Ref(image) + " >> >>", "") : 0;
        string pageResourceXObjects = directImageAlias ? "/XObject << /Direct " + Ref(image) + " >>"
            : otherResourceAlias ? "/XObject << /Unused " + Ref(otherForm) + " >>" : "";
        int structure = taggedObjr ? Add("") : 0;
        int structureElement = taggedObjr ? Add("") : 0;
        if (taggedObjr)
        {
            objects[structure - 1] = Encoding.ASCII.GetBytes("<< /Type /StructTreeRoot /K [" + Ref(structureElement)
                + "] /ParentTree << /Nums [] >> /ParentTreeNextKey 0 >>");
            objects[structureElement - 1] = Encoding.ASCII.GetBytes("<< /Type /StructElem /S /Form /P " + Ref(structure)
                + " /Pg " + Ref(pageOne) + " /K << /Type /OBJR /Pg " + Ref(pageOne) + " /Obj " + Ref(widgetOne) + " >> >>");
        }
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree)
            + " /AcroForm " + Ref(acroForm) + (taggedObjr ? " /MarkInfo << /Marked true >> /StructTreeRoot " + Ref(structure) : "") + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (shared ? " " + Ref(pageTwo) : "") + "] /Count " + (shared ? "2" : "1") + " >>");
        string annotsOne = hierarchy || multipleWidgets
            ? "[" + Ref(widgetOne) + (multipleWidgets ? " " + Ref(widgetTwo) : "") + "]" : "[" + Ref(widgetOne) + "]";
        string annotsTwo = shared ? "[" + Ref(widgetTwo) + "]" : "[]";
        objects[pageOne - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << " + pageResourceXObjects + " >> /Contents " + Ref(pageContentOne)
            + " /Annots " + annotsOne + " >>");
        if (shared) objects[pageTwo - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << >> /Contents " + Ref(pageContentTwo) + " /Annots " + annotsTwo + " >>");

        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = pdf.Length;
            pdf.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            pdf.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            pdf.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root ").Append(Ref(catalog))
            .Append(" >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (pdf.Length > 65536) throw new InvalidOperationException("The fixed Widget-appearance teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] PatternSource(string scenario)
    {
        bool twoPages = scenario is "pattern-cell-cross-page" or "pattern-cell-refuse-shared";
        bool multiplePaints = scenario == "pattern-cell-multiple-paints";
        bool directImage = scenario == "pattern-cell-direct-image";
        bool nestedCellContent = scenario == "pattern-cell-nested-content";
        bool patternOwnedByForm = scenario == "pattern-cell-owned-by-form";
        var objects = new List<byte[]>();
        int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
        int AddStream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + bytes.Length.ToString(CultureInfo.InvariantCulture)
                + " " + entries + " >>\nstream\n"));
            stream.Write(bytes); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        int catalog = Add(""); int tree = Add(""); int pageOne = Add("");
        int pageTwo = twoPages ? Add("") : 0;
        int image = AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8"
            + " /ColorSpace /DeviceRGB /Decode [0 1 0 1 0 1] /Interpolate false /Filter /ASCIIHexDecode", "FF0000>\n");
        int cellResources = Add("<< /XObject << /Image " + Ref(image) + " >> >>");
        string cell = "q\n1 0 0 1 0 0 cm\n/Image Do\nQ\n";
        if (nestedCellContent) cell += "0 0 0 rg 0 0 0.25 0.25 re f\n";
        int pattern = AddStream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1"
            + " /BBox [0 0 1 1] /XStep 1 /YStep 1 /Matrix [1 0 0 1 0 0] /Resources " + Ref(cellResources), cell);
        string Paint(double x, double y) => "/Pattern cs /Cell scn\n"
            + x.ToString(CultureInfo.InvariantCulture) + " " + y.ToString(CultureInfo.InvariantCulture)
            + " 10 10 re f\n";
        string patternResources = "<< /Cell " + Ref(pattern) + " >>";
        int form = 0;
        if (patternOwnedByForm)
        {
            string formResources = "<< /Pattern " + patternResources + " >>";
            form = AddStream("/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources " + formResources,
                "/Pattern cs /Cell scn\n0 0 10 10 re f\n");
        }
        string PageResources()
        {
            string xObjects = directImage ? " /XObject << /Direct " + Ref(image) + " >>" : "";
            if (patternOwnedByForm) xObjects = " /XObject << /Unused " + Ref(form) + " >>";
            return "<< /Pattern " + patternResources + xObjects + " >>";
        }
        string pagePaint = scenario == "pattern-cell-boundary-contact" ? Paint(10, 10)
            : Paint(10, 10);
        if (multiplePaints) pagePaint += Paint(30, 10);
        if (directImage) pagePaint += "q 1 0 0 1 50 50 cm /Direct Do Q\n";
        int contentOne = AddStream("", pagePaint);
        int contentTwo = twoPages ? AddStream("", Paint(100, 10)) : 0;

        string Page(int content, string resources) => "<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + resources + " /Contents " + Ref(content) + " >>";
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(pageOne)
            + (twoPages ? " " + Ref(pageTwo) : "") + "] /Count " + (twoPages ? "2" : "1") + " >>");
        objects[pageOne - 1] = Encoding.ASCII.GetBytes(Page(contentOne, PageResources()));
        if (twoPages) objects[pageTwo - 1] = Encoding.ASCII.GetBytes(Page(contentTwo, PageResources()));

        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n");
            text.Append(Encoding.ASCII.GetString(objects[index])).Append("\nendobj\n");
        }
        int xref = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root ").Append(Ref(catalog)).Append(" >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (text.Length > 65536) throw new InvalidOperationException("The fixed tiling-pattern teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] JpxAlphaSource(string recipe, bool gray = false)
    {
        string fixtureName = gray ? "sample-codec/jp2-gray-alpha-lossless.jp2" : "sample-codec/jp2-rgba-lossless.jp2";
        using var fixture = typeof(RedactionImageSample).Assembly.GetManifestResourceStream(fixtureName)
            ?? throw new InvalidOperationException("The fixed I33 JPX alpha fixture is missing.");
        using var payload = new MemoryStream();
        fixture.CopyTo(payload);
        byte[] jpx = payload.ToArray();
        try
        {
            var objects = new List<byte[]>();
            int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
            int AddStream(string dictionary, byte[] body)
            {
                using var stream = new MemoryStream();
                byte[] header = Encoding.ASCII.GetBytes("<< /Length " + body.Length.ToString(CultureInfo.InvariantCulture)
                    + " " + dictionary + " >>\nstream\n");
                stream.Write(header); stream.Write(body); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
                objects.Add(stream.ToArray()); return objects.Count;
            }
            string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

            int catalog = Add("");
            int tree = Add("");
            int page = Add("");
            string alphaMode = recipe is "jpx-alpha-associated-refusal" or "jpx-intrinsic-alpha-associated-refusal" or "jpx-gray-alpha-associated-refusal" ? "2" : "1";
            string sampleProfile = recipe.StartsWith("jpx-intrinsic-alpha-", StringComparison.Ordinal) || gray
                ? " /BitsPerComponent 8 /Interpolate " + (recipe is "jpx-intrinsic-alpha-crop-refusal" or "jpx-gray-alpha-profile-refusal" ? "true" : "false") : string.Empty;
            string colorSpace = gray ? "/DeviceGray" : "/DeviceRGB";
            int image = AddStream("/Type /XObject /Subtype /Image /Width 16 /Height 16 /ColorSpace " + colorSpace
                + sampleProfile + " /SMaskInData " + alphaMode + " /Filter /JPXDecode", jpx);

            string resources;
            string pagePaint;
            if (recipe is "jpx-alpha-form-shared" or "jpx-intrinsic-alpha-form-shared" or "jpx-intrinsic-alpha-crop-form-shared" or "jpx-gray-alpha-form-shared" or "jpx-gray-alpha-crop-form-shared")
            {
                int child = AddStream("/Type /XObject /Subtype /Form /BBox [0 0 100 100]"
                    + " /Resources << /XObject << /Image " + Ref(image) + " >> >>",
                    Encoding.ASCII.GetBytes("q 40 0 0 40 20 20 cm /Image Do Q\n"));
                int parent = AddStream("/Type /XObject /Subtype /Form /BBox [0 0 100 100]"
                    + " /Resources << /XObject << /Child " + Ref(child) + " >> >>",
                    Encoding.ASCII.GetBytes("q /Child Do Q\n"));
                resources = "<< /XObject << /Root " + Ref(parent) + " >> >>";
                pagePaint = "q /Root Do Q\nq 1 0 0 1 100 0 cm /Root Do Q\n";
            }
            else
            {
                resources = "<< /XObject << /Image " + Ref(image) + " >> >>";
                pagePaint = recipe is "jpx-intrinsic-alpha-crop-refusal" or "jpx-gray-alpha-profile-refusal"
                    ? "q 100 0 0 100 0 0 cm /Image Do Q\n"
                    : recipe == "jpx-intrinsic-alpha-crop-uncertifiable-source"
                    ? "q 0 0 0 40 60 30 cm /Image Do Q\n"
                    : recipe.StartsWith("jpx-intrinsic-alpha-crop", StringComparison.Ordinal)||recipe.StartsWith("jpx-gray-alpha-crop", StringComparison.Ordinal)
                        ? "q 4 1 -1 4 60 30 cm /Image Do Q\n"
                        : recipe.StartsWith("jpx-intrinsic-alpha-", StringComparison.Ordinal)||gray
                            ? "q 100 0 0 100 0 0 cm /Image Do Q\n"
                            : "q 100 0 0 100 50 50 cm /Image Do Q\n";
            }
            int content = AddStream("", Encoding.ASCII.GetBytes(pagePaint));
            objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
            objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(page) + "] /Count 1 >>");
            objects[page - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
                + " /MediaBox [0 0 240 180] /Resources " + resources + " /Contents " + Ref(content) + " >>");

            using var output = new MemoryStream();
            void WriteAscii(string value) => output.Write(Encoding.ASCII.GetBytes(value));
            WriteAscii("%PDF-1.7\n");
            var offsets = new long[objects.Count + 1];
            for (int index = 0; index < objects.Count; index++)
            {
                offsets[index + 1] = output.Position;
                WriteAscii((index + 1).ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
                output.Write(objects[index]);
                WriteAscii("\nendobj\n");
            }
            long xref = output.Position;
            WriteAscii("xref\n0 " + offsets.Length.ToString(CultureInfo.InvariantCulture)
                + "\n0000000000 65535 f \n");
            for (int index = 1; index < offsets.Length; index++)
                WriteAscii(offsets[index].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            WriteAscii("trailer\n<< /Size " + offsets.Length.ToString(CultureInfo.InvariantCulture) + " /Root " + Ref(catalog)
                + " >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            if (output.Length > 65536) throw new InvalidOperationException("The fixed JPX alpha teaching source exceeds its cap.");
            return output.ToArray();
        }
        finally { Array.Clear(jpx); }
    }

    private static byte[] HardMaskSource(string recipe)
    {
        string prefix = recipe.StartsWith("hardmask-gray8-", StringComparison.Ordinal) ? "hardmask-gray8-"
            : recipe.StartsWith("hardmask-rgb8-", StringComparison.Ordinal) ? "hardmask-rgb8-" : "hardmask-cmyk8-";
        string colorSpace = prefix == "hardmask-gray8-" ? "/DeviceGray" : prefix == "hardmask-rgb8-" ? "/DeviceRGB" : "/DeviceCMYK";
        int components = prefix == "hardmask-gray8-" ? 1 : prefix == "hardmask-rgb8-" ? 3 : 4;
        string decodePairs = components == 1 ? "[0 1]" : components == 3 ? "[0 1 0 1 0 1]" : "[0 1 0 1 0 1 0 1]";
        bool Is(string suffix) => recipe == prefix + suffix;
        var objects = new List<byte[]>();
        int Add(string value) { objects.Add(Encoding.ASCII.GetBytes(value)); return objects.Count; }
        int AddStream(string dictionary, byte[] body)
        {
            using var stream = new MemoryStream();
            stream.Write(Encoding.ASCII.GetBytes("<< /Length " + body.Length.ToString(CultureInfo.InvariantCulture)
                + " " + dictionary + " >>\nstream\n"));
            stream.Write(body); stream.Write(Encoding.ASCII.GetBytes("\nendstream"));
            objects.Add(stream.ToArray()); return objects.Count;
        }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";

        var color = new StringBuilder(16 * 16 * components * 2 + 2);
        var mask = new StringBuilder(16 * 16 / 4 + 2);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
                for (int component = 0; component < components; component++)
                {
                    int value = components switch
                    {
                        1 => x * 13 + y * 7,
                        3 => component switch { 0 => x * 13, 1 => y * 17, _ => (x + y) * 7 },
                        _ => component switch { 0 => x * 13, 1 => y * 11, 2 => x * y, _ => 64 + x + y }
                    };
                    color.Append((value & 255).ToString("X2", CultureInfo.InvariantCulture));
                }
            color.Append('\n');
            for (int byteIndex = 0; byteIndex < 2; byteIndex++)
            {
                int packed = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int x = byteIndex * 8 + bit;
                    if ((x + y) % 5 != 0) packed |= 1 << (7 - bit);
                }
                mask.Append(packed.ToString("X2", CultureInfo.InvariantCulture));
            }
            mask.Append('\n');
        }
        color.Append('>'); mask.Append('>');
        int catalog = Add(""); int tree = Add(""); int page = Add("");
        int hardMask = AddStream("/Type /XObject /Subtype /Image /Width 16 /Height 16 /ImageMask true /BitsPerComponent 1"
            + (Is("sample-reversed") ? " /Decode [1 0]" : "")
            + " /Interpolate false /Filter /ASCIIHexDecode", Encoding.ASCII.GetBytes(mask.ToString()));
        int parent = AddStream("/Type /XObject /Subtype /Image /Width 16 /Height 16 /BitsPerComponent 8"
            + " /ColorSpace " + colorSpace + " /Decode " + decodePairs
            + " /Interpolate false /Mask " + Ref(hardMask) + " /Filter /ASCIIHexDecode", Encoding.ASCII.GetBytes(color.ToString()));
        string resources = "<< /XObject << /Selected " + Ref(parent) + " >> >>";
        string paint = "q 100 0 0 100 0 0 cm /Selected Do Q\n";
        if (Is("shared-parent") || Is("refuse-shared") || Is("crop-divergent"))
            paint += "q 100 0 0 100 100 0 cm /Selected Do Q\n";
        if (Is("independent-mask"))
        {
            resources = "<< /XObject << /Selected " + Ref(parent) + " /MaskUse " + Ref(hardMask) + " >> >>";
            paint += "q 20 0 0 20 180 20 cm /MaskUse Do Q\n";
        }
        if (Is("shared-mask"))
        {
            int otherParent = AddStream("/Type /XObject /Subtype /Image /Width 16 /Height 16 /BitsPerComponent 8"
                + " /ColorSpace " + colorSpace + " /Decode " + decodePairs
                + " /Interpolate false /Mask " + Ref(hardMask) + " /Filter /ASCIIHexDecode", Encoding.ASCII.GetBytes(color.ToString()));
            resources = "<< /XObject << /Selected " + Ref(parent) + " /Other " + Ref(otherParent) + " >> >>";
            paint += "q 20 0 0 20 180 20 cm /Other Do Q\n";
        }
        if (Is("nested-form"))
        {
            int child = AddStream("/Type /XObject /Subtype /Form /BBox [0 0 100 100]"
                + " /Resources << /XObject << /Selected " + Ref(parent) + " >> >>",
                Encoding.ASCII.GetBytes("q 40 0 0 40 20 20 cm /Selected Do Q\n"));
            int root = AddStream("/Type /XObject /Subtype /Form /BBox [0 0 100 100]"
                + " /Resources << /XObject << /Child " + Ref(child) + " >> >>",
                Encoding.ASCII.GetBytes("q /Child Do Q\n"));
            resources = "<< /XObject << /Root " + Ref(root) + " >> >>";
            paint = "q /Root Do Q\nq 1 0 0 1 100 0 cm /Root Do Q\n";
        }
        if (Is("crop-transformed") || Is("crop-sample"))
            paint = "q 4 1 -1 4 60 30 cm /Selected Do Q\n";
        if (Is("crop-uncertifiable-source"))
            paint = "q 0 0 0 40 60 30 cm /Selected Do Q\n";
        int content = AddStream("", Encoding.ASCII.GetBytes(paint));
        objects[catalog - 1] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        objects[tree - 1] = Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [" + Ref(page) + "] /Count 1 >>");
        objects[page - 1] = Encoding.ASCII.GetBytes("<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources " + resources + " /Contents " + Ref(content) + " >>");

        using var output = new MemoryStream();
        void WriteAscii(string value) => output.Write(Encoding.ASCII.GetBytes(value));
        WriteAscii("%PDF-1.7\n"); var offsets = new long[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = output.Position;
            WriteAscii((index + 1).ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
            output.Write(objects[index]); WriteAscii("\nendobj\n");
        }
        long xref = output.Position;
        WriteAscii("xref\n0 " + offsets.Length.ToString(CultureInfo.InvariantCulture) + "\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            WriteAscii(offsets[index].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        WriteAscii("trailer\n<< /Size " + offsets.Length.ToString(CultureInfo.InvariantCulture) + " /Root " + Ref(catalog)
            + " >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
        if (output.Length > 65536) throw new InvalidOperationException("The fixed hard-mask teaching source exceeds its cap.");
        return output.ToArray();
    }

    private static string LowBitSamples(int precision,int components)
    {
        int rowSamples=2*components,perByte=8/precision,mask=(1<<precision)-1;
        var hex=new StringBuilder();
        for(int row=0;row<2;row++)
        {
            int rowBytes=(rowSamples*precision+7)/8;
            for(int packedIndex=0;packedIndex<rowBytes;packedIndex++)
            {
                int packed=0;
                for(int slot=0;slot<perByte;slot++)
                {
                    int sample=packedIndex*perByte+slot;if(sample>=rowSamples)break;
                    int value=(sample+row+1)&mask;
                    packed|=value<<(8-precision-slot*precision);
                }
                hex.Append(packed.ToString("X2",CultureInfo.InvariantCulture));
            }
        }
        return hex.Append(">\n").ToString();
    }
}
