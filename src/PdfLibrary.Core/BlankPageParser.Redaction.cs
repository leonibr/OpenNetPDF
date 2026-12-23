namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private IPdfRedactionOperation? redactionOperation;
    private Action<PdfRedactionOperator>? redactionObserver;
    private int redactionPage;
    private PdfRedactionImageFormInvocation? redactionFormInvocation;

    private static PdfRedactionSourceIdentity? RedactionPatternIdentity(SourcePatternDefinition? pattern)
        => pattern?.Stream is { } stream ? new(stream.Object, stream.Generation) : null;

    private PdfRedactionSourceIdentity? RedactionPatternCellIdentity
        => renderingTilingCapture?.Node.Stream is { } stream ? new(stream.Object, stream.Generation) : null;

    internal void SelectRedaction(IPdfRedactionOperation operation, Action<PdfRedactionOperator> observer)
    { redactionOperation = operation; redactionObserver = observer; }
    internal void RedactionPage(int page) => redactionPage = page;

    private async ValueTask ValidateImageRedactionForm(Reference identity, long origin, bool asynchronous)
    {
        var operation = redactionOperation!;
        var source = asynchronous ? await ReadImportObjectAsync(identity).ConfigureAwait(false) : ReadImportObject(identity);
        if (!source.Stream || source.Value is not Dictionary dictionary
            || !TryGet(dictionary, "Subtype", out var subtype) || subtype is not Name form || !Matches(form.Bytes, "Form"))
            throw operation.Unsupported("I64-image-form-profile");
        bool hasGroup = TryGet(dictionary, "Group", out var rawGroup);
        if (hasGroup)
        {
            if (operation is not IPdfImageRedactionOperation { ImageRemovalRequestCount: > 0 })
                throw operation.Unsupported("I64-image-group-closure");
            await ValidateImageRedactionGroupProfile(dictionary, rawGroup, asynchronous, origin).ConfigureAwait(false);
        }
        foreach (var entry in dictionary.Items)
        {
            operation.Work(1);
            if (Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype") || Matches(entry.Key, "FormType")
                || Matches(entry.Key, "BBox") || Matches(entry.Key, "Matrix") || Matches(entry.Key, "Resources")
                || Matches(entry.Key, "Length") || Matches(entry.Key, "Filter") || Matches(entry.Key, "DecodeParms")
                || hasGroup && Matches(entry.Key, "Group")) continue;
            throw operation.Unsupported(hasGroup ? "I64-image-group-closure" : "I64-image-form-profile");
        }
        if (!TryGet(dictionary, "Resources", out var resources)) throw operation.Unsupported("I64-image-form-profile");
        var resolved = asynchronous ? await ResolveAsyncResourceValue(resources).ConfigureAwait(false) : ResolveTextValue(resources);
        if (resolved is not Dictionary) throw operation.Unsupported("I64-image-form-profile");
    }

    private async ValueTask ValidateImageRedactionGroupProfile(Dictionary form, Value rawGroup, bool asynchronous, long origin)
    {
        var operation = redactionOperation!;
        async ValueTask<Value> ResolveAsync(Value value)
            => asynchronous ? await ResolveAsyncResourceValue(value).ConfigureAwait(false) : ResolveTextValue(value);

        if (!TryGet(form, "Type", out var rawType) || await ResolveAsync(rawType).ConfigureAwait(false) is not Name type
            || !Matches(type.Bytes, "XObject") || !TryGet(form, "FormType", out var rawFormType)
            || await ResolveAsync(rawFormType).ConfigureAwait(false) is not Number { Integer: 1 }
            || !TryGet(form, "BBox", out var rawBox)
            || await ResolveAsync(rawBox).ConfigureAwait(false) is not Array { Items.Count: 4 } box)
            throw operation.Unsupported("I64-image-group-closure");
        var x0 = await Scalar(box.Items[0]).ConfigureAwait(false); var y0 = await Scalar(box.Items[1]).ConfigureAwait(false);
        var x1 = await Scalar(box.Items[2]).ConfigureAwait(false); var y1 = await Scalar(box.Items[3]).ConfigureAwait(false);
        if (x0 != 0 || y0 != 0 || x1 <= 0 || y1 <= 0) throw operation.Unsupported("I64-image-group-closure");
        if (TryGet(form, "Matrix", out var rawMatrix))
        {
            if (await ResolveAsync(rawMatrix).ConfigureAwait(false) is not Array { Items.Count: 6 } matrix
                || await Scalar(matrix.Items[0]).ConfigureAwait(false) != 1
                || await Scalar(matrix.Items[1]).ConfigureAwait(false) != 0
                || await Scalar(matrix.Items[2]).ConfigureAwait(false) != 0
                || await Scalar(matrix.Items[3]).ConfigureAwait(false) != 1
                || await Scalar(matrix.Items[4]).ConfigureAwait(false) != 0
                || await Scalar(matrix.Items[5]).ConfigureAwait(false) != 0)
                throw operation.Unsupported("I64-image-group-closure");
        }
        if (await ResolveAsync(rawGroup).ConfigureAwait(false) is not Dictionary group)
            throw operation.Unsupported("I64-image-group-closure");
        foreach (var entry in group.Items)
        {
            operation.Work(1);
            if (!Matches(entry.Key, "S") && !Matches(entry.Key, "I") && !Matches(entry.Key, "K") && !Matches(entry.Key, "CS"))
                throw operation.Unsupported("I64-image-group-closure");
        }
        if (group.Items.Count != 4 || !TryGet(group, "S", out var rawSubtype)
            || await ResolveAsync(rawSubtype).ConfigureAwait(false) is not Name subtype || !Matches(subtype.Bytes, "Transparency")
            || !TryGet(group, "I", out var rawIsolated) || await ResolveAsync(rawIsolated).ConfigureAwait(false) is not Boolean { IsTrue: true }
            || !TryGet(group, "K", out var rawKnockout) || await ResolveAsync(rawKnockout).ConfigureAwait(false) is not Boolean { IsTrue: false }
            || !TryGet(group, "CS", out var rawColorSpace) || await ResolveAsync(rawColorSpace).ConfigureAwait(false) is not Name colorSpace
            || !Matches(colorSpace.Bytes, "DeviceRGB"))
            throw operation.Unsupported("I64-image-group-closure");
        if (!TryGet(form, "Resources", out var rawResources)
            || await ResolveAsync(rawResources).ConfigureAwait(false) is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "XObject", out var rawXObjects)
            || await ResolveAsync(rawXObjects).ConfigureAwait(false) is not Dictionary xobjects)
            throw operation.Unsupported("I64-image-group-closure");
        Dictionary? parentImage=null;Reference? parentReference=null;
        Dictionary? hardMask=null;Reference? hardMaskReference=null;
        foreach (var entry in xobjects.Items)
        {
            operation.Work(1);
            if (entry.Value is not Reference image)
                throw operation.Unsupported("I64-image-group-closure");
            var source = asynchronous ? await ReadImportObjectAsync(image).ConfigureAwait(false) : ReadImportObject(image);
            if (!source.Stream || source.Value is not Dictionary imageDictionary
                || !TryGet(imageDictionary, "Subtype", out var rawImageSubtype)
                || await ResolveAsync(rawImageSubtype).ConfigureAwait(false) is not Name imageSubtype
                || !Matches(imageSubtype.Bytes, "Image"))
                throw operation.Unsupported("I64-image-group-closure");
            bool isMask=await ImageRedactionStencil(imageDictionary,asynchronous,origin).ConfigureAwait(false);
            if(isMask)
            {
                if(hardMask is not null)throw operation.Unsupported("I64-image-mask-shared");
                hardMask=imageDictionary;hardMaskReference=image;
            }
            else
            {
                if(parentImage is not null)throw operation.Unsupported("I64-image-group-closure");
                parentImage=imageDictionary;parentReference=image;
            }
        }
        if(parentImage is null||parentReference is null)
            throw hardMask is not null?operation.Unsupported("I64-image-mask"):operation.Unsupported("I64-image-group-closure");
        if(await HasResolvedValue(parentImage,"SMask").ConfigureAwait(false)
            ||await HasResolvedValue(parentImage,"Matte").ConfigureAwait(false))
            throw operation.Unsupported("I64-image-mask");
        if(TryGet(parentImage,"SMaskInData",out var rawIntrinsicAlpha)
            &&await ResolveAsync(rawIntrinsicAlpha).ConfigureAwait(false) is Number{Integer:1})
        {
            if(await HasResolvedValue(parentImage,"Mask").ConfigureAwait(false)
                ||TryGet(parentImage,"ImageMask",out var rawIntrinsicImageMask)
                    &&await ResolveAsync(rawIntrinsicImageMask).ConfigureAwait(false) is Boolean{IsTrue:true})
                throw operation.Unsupported("I64-image-mask");
            if(!TryGet(parentImage,"Filter",out var rawJpxFilters))throw operation.Unsupported("I64-image-profile");
            var jpxFilters=await ResolveAsync(rawJpxFilters).ConfigureAwait(false);
            Value terminalFilter=jpxFilters;
            if(jpxFilters is Array filterArray)
            {
                if(filterArray.Items.Count==0)throw budget.Malformed(origin);
                terminalFilter=filterArray.Items[^1];
            }
            if(await ResolveAsync(terminalFilter).ConfigureAwait(false) is not Name terminalName
                ||!Matches(terminalName.Bytes,"JPXDecode"))
                throw operation.Unsupported("I64-image-profile");
        }
        bool intrinsicAlpha=await ImageRedactionHasJpxIntrinsicAlpha(parentImage,asynchronous,origin).ConfigureAwait(false);
        if(TryGet(parentImage,"SMaskInData",out var rawAlpha)
            &&(await ResolveAsync(rawAlpha).ConfigureAwait(false) is Number{Real:not 0})&&!intrinsicAlpha)
            throw operation.Unsupported("I64-image-mask");
        if(TryGet(parentImage,"ImageMask",out var rawParentMask)
            &&await ResolveAsync(rawParentMask).ConfigureAwait(false) is Boolean{IsTrue:true})
            throw operation.Unsupported("I64-image-mask");

        bool parentHasMask=await HasResolvedValue(parentImage,"Mask").ConfigureAwait(false);
        if(parentHasMask&&(!TryGet(parentImage,"Mask",out var rawParentHardMask)||rawParentHardMask is not Reference))
            throw operation.Unsupported("I64-image-mask");
        var parentHardMask=await ImageRedactionHardMaskIdentity(parentImage,asynchronous).ConfigureAwait(false);
        if(parentHasMask&&parentHardMask is null)throw operation.Unsupported("I64-image-mask");
        if(hardMask is null)
        {
            if(parentHardMask is not null)throw operation.Unsupported("I64-image-mask-shared");
            if(xobjects.Items.Count!=1)throw operation.Unsupported("I64-image-group-closure");
            if(intrinsicAlpha)
            {
                if(!TryGet(parentImage,"ColorSpace",out var rawIntrinsicColorSpace)
                    ||await ResolveAsync(rawIntrinsicColorSpace).ConfigureAwait(false) is not Name parentColorSpace
                    ||!Matches(parentColorSpace.Bytes,"DeviceRGB"))
                    throw operation.Unsupported("I64-image-profile");
                _=await ImageDimension(parentImage,"Width","I64-image-profile").ConfigureAwait(false);
                _=await ImageDimension(parentImage,"Height","I64-image-profile").ConfigureAwait(false);
            }
        }
        else
        {
            if(parentHardMask is null)throw operation.Unsupported("I64-image-mask-shared");
            if(parentHardMask.Value.Object!=hardMaskReference!.Object||parentHardMask.Value.Generation!=hardMaskReference.Generation)
                throw operation.Unsupported("I64-image-mask-shared");
            if(xobjects.Items.Count!=2)throw operation.Unsupported("I64-image-group-closure");
            if(!TryGet(parentImage,"ColorSpace",out var rawMaskedColorSpace)
                ||await ResolveAsync(rawMaskedColorSpace).ConfigureAwait(false) is not Name parentColorSpace
                ||!Matches(parentColorSpace.Bytes,"DeviceRGB")
                ||!TryGet(parentImage,"BitsPerComponent",out var rawParentBits)
                ||await ResolveAsync(rawParentBits).ConfigureAwait(false) is not Number{Integer:8})
                throw operation.Unsupported("I64-image-profile");
            var width=await ImageDimension(parentImage,"Width","I64-image-profile").ConfigureAwait(false);
            var height=await ImageDimension(parentImage,"Height","I64-image-profile").ConfigureAwait(false);
            if(await ImageDimension(hardMask,"Width","I64-image-mask").ConfigureAwait(false)!=width
                ||await ImageDimension(hardMask,"Height","I64-image-mask").ConfigureAwait(false)!=height)
                throw operation.Unsupported("I64-image-mask");
            if(!TryGet(hardMask,"Interpolate",out var rawInterpolate)
                ||await ResolveAsync(rawInterpolate).ConfigureAwait(false) is not Boolean{IsTrue:false})
                throw operation.Unsupported("I64-image-mask");
        }

        async ValueTask<bool> HasResolvedValue(Dictionary dictionary,string key)
            =>TryGet(dictionary,key,out var value)&&await ResolveAsync(value).ConfigureAwait(false) is not Null;
        async ValueTask<int> ImageDimension(Dictionary dictionary,string key,string refusal)
        {
            if(!TryGet(dictionary,key,out var raw)||await ResolveAsync(raw).ConfigureAwait(false) is not Number{Integer:>0 and <=int.MaxValue} number)
                throw operation.Unsupported(refusal);
            return (int)number.Integer!.Value;
        }

        async ValueTask<double> Scalar(Value value)
        {
            operation.Work(1);
            if (await ResolveAsync(value).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real))
                throw operation.Unsupported("I64-image-group-closure");
            return number.Real;
        }
    }

    private void RequireRedactionCatalogProfile(Dictionary catalog)
    {
        if (redactionOperation is not { } operation) return;
        foreach (var pair in catalog.Items)
        {
            operation.Work(1);
            if (Matches(pair.Key,"Type") || Matches(pair.Key,"Pages") || Matches(pair.Key,"Version")) continue;
            if (pair.Value is Null) continue;
            if ((sanitizationMetadataSelected || sanitizationAttachmentsSelected) && Matches(pair.Key, "Metadata")) continue;
            if ((sanitizationAttachmentsSelected || sanitizationAttachmentPassThrough)
                && (Matches(pair.Key, "Names") || Matches(pair.Key, "Collection") || Matches(pair.Key, "AF"))) continue;
            if (operation is IPdfSanitizationOperation sanitization)
                throw sanitization.UnsupportedSanitization(Matches(pair.Key, "StructTreeRoot") || Matches(pair.Key, "MarkInfo")
                    ? "I65-semantic-closure" : "I65-unmodeled-owner");
            throw operation.Unsupported(Matches(pair.Key,"StructTreeRoot") || Matches(pair.Key,"MarkInfo")
                ? "I63-semantic-closure" : "I63-content-profile");
        }
    }

    private void ObserveRedactionOperator(string name, Value?[] operands, int count, TextMatrix matrix,
        Reference? reference, long origin, int depth, bool hasPath, int graphicsDepth, int baseGraphicsDepth,
        long? identityOffset = null, PdfRedactionSourceIdentity? patternUse = null,
        PdfRedactionSourceIdentity? patternStrokeUse = null)
    {
        if (redactionOperation is not { } operation) return;
        bool patternCell = RedactionPatternCellIdentity is not null;
        operation.Check();
        if (depth > 0 && redactionFormInvocation is null || currentTransparencyResource is not null)
            throw operation.Unsupported(patternCell ? "I64-image-pattern-closure" : "I63-content-profile");
        if (reference is null) throw operation.Unsupported(patternCell ? "I64-image-pattern-closure" : "I63-content-profile");
        if (redactionFormInvocation is { IsTransparencyGroup: true } && name is not ("q" or "Q" or "cm" or "Do"))
            throw operation.Unsupported("I64-image-group-closure");
        if (patternCell && name is not ("q" or "Q" or "cm" or "Do"))
            throw operation.Unsupported("I64-image-pattern-closure");
        if (ObserveRedactionTextOperator(name,operands,count,matrix,reference,identityOffset??origin)) return;
        if (name is "cs" or "CS" or "sc" or "SC" or "scn" or "SCN")
        {
            if (patternCell) throw operation.Unsupported("I64-image-pattern-closure");
            return;
        }
        if (name is "W" or "W*") throw operation.Unsupported(patternCell ? "I64-image-pattern-closure" : "I63-clip-dependency");
        if (name is "BDC" or "BMC" or "EMC" or "DP" or "MP") throw operation.Unsupported(patternCell ? "I64-image-pattern-closure" : "I63-semantic-closure");
        if (name == "BI") throw operation.Unsupported(patternCell ? "I64-image-pattern-closure" : "I63-image-required");
        // The original interpreter validates the target role. Pattern-cell Do
        // facts are tagged here and completed by the actual image acquisition.
        if (name == "Do")
        {
            if (patternCell)
            {
                if (count != 1 || operands[0] is not Name) throw operation.Unsupported("I64-image-pattern-closure");
                operation.Reserve(128); operation.Work(1);
                redactionObserver!(new(redactionPage, reference.Object, reference.Generation,
                    identityOffset ?? origin, "Do", [], -1, null,
                    new(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F))
                    { PatternCellIdentity = RedactionPatternCellIdentity });
            }
            return;
        }
        int arity = name switch
        {
            "q" or "Q" or "h" or "n" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*" => 0,
            "w" or "J" or "j" or "M" or "i" or "g" or "G" or "ri" => 1,
            "m" or "l" or "d" => 2,
            "rg" or "RG" => 3,
            "re" or "v" or "y" or "k" or "K" => 4,
            "cm" or "c" => 6,
            _ => throw operation.Unsupported(patternCell ? "I64-image-pattern-closure" : "I63-content-profile")
        };
        if (count != arity) throw budget.Malformed(origin);
        if(name=="Q"&&graphicsDepth==baseGraphicsDepth)throw budget.Malformed(origin);
        if(name is "l" or "c" or "v" or "y" or "h" or "s" or "b" or "b*" && !hasPath)throw budget.Malformed(origin);
        if(name is "w" or "J" or "j" or "M" or "d")ValidateSourceLineOperator(name,operands,count,origin);
        int values = count, dashCount = -1; string? renderingIntent = null;
        Array? dash = null;
        if (name == "d")
        {
            if (operands[0] is not Array array) throw budget.Malformed(origin);
            dash = array; dashCount = array.Items.Count; values = checked(dashCount + 1);
        }
        else if (name == "ri")
        {
            if (operands[0] is not Name intent) throw budget.Malformed(origin);
            renderingIntent = Matches(intent.Bytes,"AbsoluteColorimetric") ? "AbsoluteColorimetric"
                : Matches(intent.Bytes,"RelativeColorimetric") ? "RelativeColorimetric"
                : Matches(intent.Bytes,"Saturation") ? "Saturation"
                : Matches(intent.Bytes,"Perceptual") ? "Perceptual" : throw operation.Unsupported("I63-content-profile");
            values = 0;
        }
        operation.Reserve(checked(192L + 8L * values)); operation.Work(checked(2L * values));
        var numbers = new double[values];
        for (int i = 0; i < values; i++)
        {
            operation.Work(1);
            Value? raw = dash is null ? operands[i] : i < dashCount ? dash.Items[i] : operands[1];
            if (raw is not Number number || !double.IsFinite(number.Real)) throw budget.Malformed(origin);
            numbers[i] = number.Real;
        }
        // Stable closed operator names, never lexer-owned strings, enter the private plan.
        operation.Work(name.Length); operation.Reserve(64L + 2L * name.Length);
        redactionObserver!(new(redactionPage, reference.Object, reference.Generation, identityOffset ?? origin, new string(name.AsSpan()),
            numbers, dashCount, renderingIntent, new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F))
            { FormInvocation = depth > 0 ? redactionFormInvocation : null,
                PatternUseIdentity = patternUse, PatternStrokeUseIdentity = patternStrokeUse,
                PatternCellIdentity = RedactionPatternCellIdentity, AppearanceAnnotationIdentity = redactionAppearanceAnnotation,
                PatternPathWasPending = hasPath });
    }
}
