namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private bool transparencyPageDeclared;
    private bool HasTransparency => transparencyStates is not null || transparencyGroups is not null || softMasks is not null || patterns is not null || patternShadings is not null || outputIntents is not null || xmpPacket is not null || HasNavigation || attachments is not null || portfolio is not null || optionalContent is not null || transparencyPageDeclared || formFontsRequireResourceSave;

    private int PrepareTransparencySave(int firstObject, PdfContentCompression compression, long outputLimit,
        CancellationToken token, long started, TimeSpan deadline, ref long work, string operation)
    {
        var planWork = work;
        RequireOptionalContentBalance(amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); });
        var oldResourceObjects = usedFontObjectCount + usedImageObjectCount;
        PrepareTransparencyResourceUses(_ => Charge(), operation);
        firstObject = checked(firstObject + usedFontObjectCount + usedImageObjectCount - oldResourceObjects);
        structureImageObjectBase=checked((int)(firstObject-savedCopiedObjects-ScaleObjectCount-PatternScopeObjectCount-usedImageObjectCount));
        NumberCopiedSaveInventory(checked((int)(firstObject - savedCopiedObjects - ScaleObjectCount - PatternScopeObjectCount)), amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); });
        var nextObject = firstObject;
        for (var group = transparencyGroups; group is not null; group = group.Next)
        { Charge(); if (group.Used) group.Object = nextObject++; }
        for (var state = transparencyStates; state is not null; state = state.Next)
        { Charge(); if (state.Used) {state.Object = nextObject++;if(state.SvgDash is not null)state.SvgDashObject=nextObject++;} }
        for (var mask = softMasks; mask is not null; mask = mask.Next)
        { Charge(); if (mask.Used) mask.Object = nextObject++; }
        nextObject = NumberPatternInventory(nextObject, _ => Charge());
        nextObject = NumberColorInventory(nextObject, _ => Charge(), operation);
        xmpObject = xmpPacket is null ? 0 : checked(nextObject++);
        nextObject = NumberNavigationInventory(nextObject, checked((int)(firstObject - PatternScopeObjectCount)), amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        nextObject = NumberAttachmentInventory(nextObject, amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        nextObject = NumberPortfolioInventory(nextObject, amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        nextObject = NumberOptionalContentInventory(nextObject, amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        PrepareOptionalObjectBindings(amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); });
        PrepareOptionalInventoryAnchors(amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        RequireCapacity(options.MaxIndirectObjects, (long)nextObject - 1, "MaxIndirectObjects", operation);
        transparencyObjectCount = nextObject - firstObject;
        PrepareColorStreams(compression, amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        PrepareXmpStream(compression, amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        PrepareShapedEncodings(token, started, deadline, ref planWork, operation);
        PreparePatternPageScopes(checked((int)(firstObject - PatternScopeObjectCount)), compression, outputLimit, token, started, deadline, ref planWork, operation);
        for (var group = transparencyGroups; group is not null; group = group.Next)
        {
            Charge(); if (!group.Used || group.Content is not { } content) continue;
            if (content.HasPath || content.Depth != 0) throw new InvalidOperationException("Group content must be balanced.");
            if (compression == PdfContentCompression.Flate)
            {
                var encoded = EncodeContent(content, null, outputLimit, ref planWork, token, started, deadline, operation);
                content.Bytes = encoded.Bytes; content.EncodedTrailer = encoded.Trailer;
            }
            else
            {
                long bytes = 0;
                EmitTransparencyContent(content, fragment =>
                {
                    CheckBoundary(token, started, deadline, operation);
                    ChargeContentWork(fragment.Length, ref planWork, operation);
                    bytes = checked(bytes + fragment.Length);
                }, ref planWork, operation);
                RequireCapacity(options.MaxContentBytesPerStream, bytes, "MaxContentBytesPerStream", operation);
                RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, bytes, "MaxLifetimeContentBytes", operation);
                lifetimeContentBytes += bytes; content.Bytes = bytes;
            }
        }
        PreparePatternStreams(compression, outputLimit, token, started, deadline, ref planWork, operation);
        AdmitAuthoredPatternTraversal(amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        AdmitAuthoredTransparencyTraversal(amount => { CheckBoundary(token, started, deadline, operation); ChargeContentWork(amount, ref planWork, operation); }, operation);
        work = planWork;
        return transparencyObjectCount;

        void Charge() { CheckBoundary(token, started, deadline, operation); ChargeContentWork(1, ref planWork, operation); }
    }

    private void PrepareTransparencyResourceUses(Action<long> charge,string operation)
    {
        ResetPatternInventory(_ => Charge());
        ResetColorInventory(_ => Charge());
        for (var intent = outputIntents; intent is not null; intent = intent.Next)
        { Charge(); if (intent.Profile is { } profile) profile.Used = profile.OutputIntentUsed = true; }
        for (var item = usedFonts; item is not null; item = item.Next) { Charge(); item.Id = 0; }
        foreach(var use in authoredFormFontUses){Charge();use.Id=-1;}
        MarkCopiedFormFontUses(_ => Charge());
        for (var item = usedImages; item is not null; item = item.Next) { Charge(); item.Id = 0; }
        // Annotation and ordinary painted AP proxies retain images independently
        // of page image memberships. The frozen typed Save roots are authoritative.
        for(var batch=copiedBatches;batch is not null;batch=batch.Next)
        foreach(var obj in batch.Objects)
        {
            Charge();if(!obj.SaveReachable||obj.ContentEditImage is not { } image)continue;
            bool found=false;for(var use=usedImages;use is not null;use=use.Next)
            {Charge();if(!ReferenceEquals(use.Image,image))continue;use.Id=-1;found=true;break;}
            if(!found)throw new InvalidOperationException("A painted image proxy has no owned resource use.");
            if(image.ColorSpaceIdentity is ColorSpaceDefinition color)color.Used=true;
        }
        for (var entry = transparencyStates; entry is not null; entry = entry.Next) { Charge(); entry.Used = false; entry.Object = entry.SvgDashObject = 0; }
        for (var entry = transparencyGroups; entry is not null; entry = entry.Next) { Charge(); entry.Used = false; entry.Object = 0; }
        for (var entry = softMasks; entry is not null; entry = entry.Next) { Charge(); entry.Used = false; entry.Object = 0; }
        for (var i = 0; i < pageCount; i++)
        {
            Charge(); Mark(pages[i].Content); MarkDefaultColors(pages[i].DefaultColors, _ => Charge());
            for (var image = pages[i].Images; image is not null; image = image.Next)
            {
                Charge(); if (image.NativeOccurrences == 0 && !image.PreserveUnused) continue;
                image.Use.Id = -1;
                if (image.Use.Image.ColorSpaceIdentity is ColorSpaceDefinition imageColor) imageColor.Used = true;
            }
            if (pages[i].BlendingColorSpaceHandle is { } pageColor) pageColor.Used = true;
            if (pages[i].StampTransparency is { } reset) reset.Used = true;
            for (var stamp = pages[i].Stamps; stamp is not null; stamp = stamp.Next)
            {
                Charge();
                if (stamp.FlattenPaint is not null) continue; // AP recipes/proxies are pinned by the form font inventory.
                if (stamp.Paragraph is { } paragraph)
                    foreach (var use in paragraph.Uses) { Charge(); use.Id = -1; }
                else stamp.Font!.Use.Id = -1;
            }
        }
        MarkPatternClosure(Mark, _ => Charge(), operation);
        // Completed groups may reference only older completed groups. This registration order is a topological traversal.
        for (var group = transparencyGroups; group is not null; group = group.Next)
        {
            Charge(); if (!group.Used) continue;
            if (group.Handle is null) throw new InvalidOperationException("An unfinished group cannot be emitted.");
            if (group.ColorSpaceHandle is { } groupColor) groupColor.Used = true;
            Mark(group.Content);
        }
        usedFontCount = usedFontObjectCount = usedImageCount = usedImageObjectCount = 0;
        for (var item = usedFonts; item is not null; item = item.Next)
        { Charge(); if (item.Id != -1) continue; item.Id = ++usedFontCount; usedFontObjectCount += FontObjectCount(item.Font); }
        for (var item = usedImages; item is not null; item = item.Next)
        { Charge(); if (item.Id != -1) continue; item.Id = ++usedImageCount; usedImageObjectCount += item.Image.ObjectCount; }
        RequireCapacity(options.MaxFonts, (long)usedFontCount + copiedFontCount, "MaxFonts", operation);

        void Charge()=>charge(1);
        void Mark(PageContent? content)
        {
            for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                Charge();
                var command = chunk.Commands[i];
                if (command.ColorSpace is { } colorSpace) colorSpace.Used = true;
                if (command.Text is { } text) text.Use.Id = -1;
                if (command.Paragraph is { } paragraph)
                    foreach (var use in paragraph.Uses) { Charge(); use.Id = -1; }
                if (command.Image is { } image)
                { image.Id = -1; if (image.Image.ColorSpaceIdentity is ColorSpaceDefinition imageColor) imageColor.Used = true; }
                if (command.Pattern is { } pattern) pattern.Used = true;
                if (command.Shading is { } shading) shading.Used = true;
                if (command.Group is { } child) child.Used = true;
                if (command.Transparency is { } state)
                {
                    state.Used = true;
                    if (state.Mask is { } mask) { mask.Used = true; mask.Group.Used = true; }
                }
            }
        }
    }

    private void EmitTransparencyContent(PageContent content, TextFragment emit, ref long work, string operation)
    {
        Span<char> buffer = stackalloc char[512];
        for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            ChargeContentWork(1, ref work, operation);
            var command = chunk.Commands[i];
            if (command.Operator is VectorOperator.Text or VectorOperator.Paragraph) { EmitTextCommand(command, emit, ref work, operation); continue; }
            if (command.Operator == VectorOperator.Image) { EmitImageCommand(command, emit, ref work, operation); continue; }
            var expected = CommandLength(command, ref work, operation);
            var length = FormatCommand(command, buffer);
            if (expected != length) throw new InvalidOperationException("Content formatting length mismatch.");
            emit(buffer[..length]);
        }
    }

    private int FormatTransparencyState(TransparencyState state, Span<char> buffer, long? origin = null)
    {
        var length = FormatColorPatternObject(buffer, 0, state.Object, origin);
        if(state.SvgDash is not null)
        {
            length=Append(buffer,length," 0 obj\n<< /Type /ExtGState /D ");length=FormatColorPatternReference(buffer,length,state.SvgDashObject,origin);
            return Append(buffer,length," 0 R >>\nendobj\n");
        }
        if (state.OverprintOnly)
        {
            length = Append(buffer, length, state.StrokeOverprint ? " 0 obj\n<< /Type /ExtGState /OP true" : " 0 obj\n<< /Type /ExtGState /OP false");
            length = Append(buffer, length, state.FillOverprint ? " /op true /OPM " : " /op false /OPM ");
            length = AppendNumber(buffer, length, state.OverprintMode);
            return Append(buffer, length, " >>\nendobj\n");
        }
        length = Append(buffer, length, " 0 obj\n<< /Type /ExtGState /CA "); length += Scalar(state.Stroke, buffer[length..]);
        length = Append(buffer, length, " /ca "); length += Scalar(state.Fill, buffer[length..]);
        length = Append(buffer, length, " /BM /"); length = Append(buffer, length, BlendName(state.Blend));
        length = Append(buffer, length, state.Shape ? " /AIS true" : " /AIS false");
        length = Append(buffer, length, state.TextKnockout ? " /TK true" : " /TK false");
        length = Append(buffer, length, " /SMask ");
        if (state.Mask is null) length = Append(buffer, length, "/None");
        else { length = FormatColorPatternReference(buffer, length, state.Mask.Object, origin); length = Append(buffer, length, " 0 R"); }
        if (state.StampReset) length = Append(buffer, length, " /OP false /op false /OPM 0 /RI /RelativeColorimetric");
        return Append(buffer, length, " >>\nendobj\n");
    }

    private static string BlendName(PdfBlendMode mode) => mode switch
    {
        PdfBlendMode.Normal => "Normal", PdfBlendMode.Multiply => "Multiply", PdfBlendMode.Screen => "Screen",
        PdfBlendMode.Overlay => "Overlay", PdfBlendMode.Darken => "Darken", PdfBlendMode.Lighten => "Lighten",
        PdfBlendMode.ColorDodge => "ColorDodge", PdfBlendMode.ColorBurn => "ColorBurn", PdfBlendMode.HardLight => "HardLight",
        PdfBlendMode.SoftLight => "SoftLight", PdfBlendMode.Difference => "Difference", PdfBlendMode.Exclusion => "Exclusion",
        PdfBlendMode.Hue => "Hue", PdfBlendMode.Saturation => "Saturation", PdfBlendMode.Color => "Color", PdfBlendMode.Luminosity => "Luminosity",
        _ => throw new InvalidOperationException("Unknown admitted blend mode.")
    };

    private int FormatMaskDefinition(MaskDefinition mask, Span<char> buffer, long? origin = null)
    {
        var length = FormatColorPatternObject(buffer, 0, mask.Object, origin);
        length = Append(buffer, length, mask.Kind == PdfSoftMaskKind.Alpha ? " 0 obj\n<< /Type /Mask /S /Alpha /G " : " 0 obj\n<< /Type /Mask /S /Luminosity /G ");
        length = FormatColorPatternReference(buffer, length, mask.Group.Object, origin); length = Append(buffer, length, " 0 R /TR /Identity");
        if (mask.Kind == PdfSoftMaskKind.Luminosity)
        {
            length = Append(buffer, length, " /BC [");
            if (mask.BackdropComponents is { } values)
                foreach (var value in values) length = TransparencyComponent(buffer, length, value);
            else if ((mask.Group.ColorSpaceHandle?.Components ?? BlendingComponents(mask.Group.ColorSpace!.Value)) == 1)
                length = TransparencyComponent(buffer, length, mask.Gray);
            else if ((mask.Group.ColorSpaceHandle?.Components ?? BlendingComponents(mask.Group.ColorSpace!.Value)) == 4)
                for (var i = 0; i < 4; i++) length = TransparencyComponent(buffer, length, 0);
            else { length = TransparencyComponent(buffer, length, mask.Red); length = TransparencyComponent(buffer, length, mask.Green); length = TransparencyComponent(buffer, length, mask.Blue); }
            length = Append(buffer, length, "]");
        }
        return Append(buffer, length, " >>\nendobj\n");
    }

    private static int AppendTransparencyGroupAttributes(Span<char> buffer, int length, bool isolated, bool knockout, PdfBlendingColorSpace? space, ColorSpaceDefinition? handle = null, PdfDocumentBuilder? producer = null, long? origin = null)
    {
        length = Append(buffer, length, " /Group << /S /Transparency");
        if (handle is not null) { length = Append(buffer, length, " /CS "); length = producer is null ? FormatColorReference(handle, buffer, length) : producer.FormatColorPatternSpace(handle, buffer, length, origin); }
        else if (space is { } selected) length = Append(buffer, length, selected == PdfBlendingColorSpace.DeviceGray ? " /CS /DeviceGray" : selected == PdfBlendingColorSpace.DeviceRgb ? " /CS /DeviceRGB" : " /CS /DeviceCMYK");
        length = Append(buffer, length, isolated ? " /I true" : " /I false");
        return Append(buffer, length, knockout ? " /K true >>" : " /K false >>");
    }

    private static int AppendPageTransparencyGroup(Span<char> buffer, int length, Page page,
        PdfDocumentBuilder? producer = null, long? origin = null)
        => page.UsesTransparency && page.Copied is null ? AppendTransparencyGroupAttributes(buffer, length, true, false, page.BlendingColorSpace, page.BlendingColorSpaceHandle, producer, origin) : length;

    private int FormatGroupHeader(GroupRecording group, Span<char> buffer, PdfContentCompression compression, long? origin = null)
    {
        var length = FormatColorPatternObject(buffer, 0, group.Object, origin);
        length = Append(buffer, length, " 0 obj\n<< /Type /XObject /Subtype /Form /FormType 1 /BBox [");
        length = TransparencyComponent(buffer, length, group.Left); length = TransparencyComponent(buffer, length, group.Bottom);
        length = TransparencyComponent(buffer, length, group.Right); length = TransparencyComponent(buffer, length, group.Top);
        length = Append(buffer, length, "] /Matrix [1 0 0 1 0 0]");
        length = AppendTransparencyGroupAttributes(buffer, length, group.Isolated, group.Knockout, group.ColorSpace, group.ColorSpaceHandle, this, origin);
        length = AppendLinearizationResourceOptionalReference(buffer, length, group.OptionalContent, origin);
        length = AppendStructureObjectParent(buffer,length,group);
        length = Append(buffer, length, " /Length "); length = AppendNumber(buffer, length, EncryptedStreamLength(group.Content?.Bytes ?? 0));
        if (compression == PdfContentCompression.Flate) length = Append(buffer, length, " /Filter /FlateDecode");
        return Append(buffer, length, " /Resources ");
    }

    private void EmitTransparencyResources(DrawingSurface surface, SavedFont[]? fonts, SavedImage[]? images, TextFragment emit, Action<long> charge, int objectBase = 0, CopiedEmitFrame[]? frames = null, bool record = false)
    {
        var copied = (surface as Page)?.Copied?.Resources;
        emit("<<");
        if (copied is not null)
        foreach (var entry in CopiedDereference(copied, charge).Entries)
        {
            charge(1); if (CopiedKey(entry.Name, "Font", charge) || CopiedKey(entry.Name, "XObject", charge) || CopiedKey(entry.Name, "ExtGState", charge) || CopiedKey(entry.Name, "Pattern", charge) || CopiedKey(entry.Name, "Shading", charge) || CopiedKey(entry.Name, "ColorSpace", charge) || CopiedKey(entry.Name, "Properties", charge)) continue;
            emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" "); EmitCopiedValue(entry.Value, objectBase, emit, charge, frames!);
        } Span<char> buffer = stackalloc char[96];
        {
            emit(" /Font <<");
            if (copied is not null) EmitOriginalFamily("Font");
            for (var item = surface.Fonts; item is not null; item = item.Next)
            {
                charge(96); var length = FormatColorPatternResource("F", item.Use.Id, item.ResourceKey, fonts![item.Use.Id - 1].FirstObject, buffer, ColorPatternEmissionOrigin(record)); emit(buffer[..length]);
            }
            emit(" >>");
        }
        emit(" /XObject <<");
        if (copied is not null) EmitOriginalFamily("XObject");
        if (surface is Page flattenedPage) EmitFormFlattenXObjects(flattenedPage, objectBase, frames!, emit, charge);
        for (var item = surface.Images; item is not null; item = item.Next)
        {
            charge(96); var length = FormatColorPatternResource("Im", item.Use.Id, item.ResourceKey, images![item.Use.Id - 1].Object, buffer, ColorPatternEmissionOrigin(record)); emit(buffer[..length]);
        }
        for (var group = transparencyGroups; group is not null; group = group.Next)
        {
            charge(1); if (!ScopeUses(surface.Content, group, null, charge)) continue;
            var length = FormatColorPatternResource("TrG", group.Id, GroupResourceKey(surface.Content, group, charge), group.Object, buffer, ColorPatternEmissionOrigin(record)); emit(buffer[..length]);
        }
        emit(" >> /ExtGState <<");
        if (copied is not null) EmitOriginalFamily("ExtGState");
        for (var state = transparencyStates; state is not null; state = state.Next)
        {
            charge(1); if (!ScopeUses(surface.Content, null, state, charge) && !ReferenceEquals((surface as Page)?.StampTransparency, state)) continue;
            var length = FormatColorPatternResource("TrS", state.Id, state.ResourceKey, state.Object, buffer, ColorPatternEmissionOrigin(record)); emit(buffer[..length]);
        }
        emit(" >>"); EmitPatternResources(surface, copied, objectBase, frames, emit, charge, record); emit(" >>");
        void EmitOriginalFamily(string family)
        {
            foreach (var entry in CopiedResourceEntries(copied!, family, charge))
            { charge(1); emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" "); EmitCopiedValue(entry.Value, objectBase, emit, charge, frames!); }
        }
    }

    private static bool ScopeUses(PageContent? content, GroupRecording? group, TransparencyState? state, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            charge(1); var command = chunk.Commands[i];
            if (group is not null && ReferenceEquals(command.Group, group) || state is not null && ReferenceEquals(command.Transparency, state)) return true;
        }
        return false;
    }

    private void EmitTransparencyObjects(long[] offsets, Func<long> position, TextFragment emit,
        Stream destination, PdfContentCompression compression, long outputLimit, SavedFont[]? fonts, SavedImage[]? images,
        Action<long> charge, Action<long> advanceCompressed, CancellationToken token, long started, TimeSpan deadline, ref long work)
    {
        Span<char> buffer = stackalloc char[1024];
        for (var state = transparencyStates; state is not null; state = state.Next)
        {
            charge(1); if (!state.Used) continue;
            offsets[state.Object] = position(); var length = FormatTransparencyState(state, buffer, position()); emit(buffer[..length]);
            if(state.SvgDash is { } dash)
            {
                offsets[state.SvgDashObject]=position();length=FormatColorPatternObject(buffer,0,state.SvgDashObject,position());length=Append(buffer,length," 0 obj\n[[");emit(buffer[..length]);
                foreach(decimal value in dash){charge(64);length=Scalar(value,buffer);buffer[length++]=' ';emit(buffer[..length]);}
                length=Append(buffer,0,"] ");length+=Scalar(state.SvgDashPhase,buffer[length..]);length=Append(buffer,length,"]\nendobj\n");emit(buffer[..length]);
            }
        }
        for (var mask = softMasks; mask is not null; mask = mask.Next)
        {
            charge(1); if (!mask.Used) continue;
            offsets[mask.Object] = position(); var length = FormatMaskDefinition(mask, buffer, position()); emit(buffer[..length]);
        }
        for (var group = transparencyGroups; group is not null; group = group.Next)
        {
            charge(1); if (!group.Used) continue;
            offsets[group.Object] = position(); var length = FormatGroupHeader(group, buffer, compression, position()); emit(buffer[..length]);
            EmitTransparencyResources(group, fonts, images, emit, charge, record: true); emit(" >>\nstream\n");
            var start = position();
            EncryptedStreamScope? encrypted = null; Exception? primary = null; bool adapterReserved = false;
            try
            {
            encrypted = BeginEncryptedStream(group.Content?.Bytes ?? 0, Ciphertext);
            if (encrypted is not null)
            {
                RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 256, "MaxAccountedStorageBytes", "Save");
                liveStorage += 256; adapterReserved = true; charge(256);
            }
            using var protectedOutput = encrypted is null ? null : new EncryptedStreamAdapter(encrypted);
            if (group.Content is { } content)
            {
                if (compression == PdfContentCompression.Flate)
                {
                    var encoded = EncodeContent(content, protectedOutput ?? destination, outputLimit - position(), ref work, token, started, deadline);
                    if (encrypted is null) advanceCompressed(encoded.Bytes);
                    if (encoded.Bytes != content.Bytes || encoded.Trailer != content.EncodedTrailer)
                        throw new InvalidOperationException("Group compression plan mismatch.");
                }
                else EmitTransparencyContent(content, encrypted is null ? emit : encrypted.Text, ref work, "Save");
            }
            encrypted?.Complete();
            }
            catch (Exception error) { primary = error; throw; }
            finally { try { encrypted?.Dispose(primary); } finally { if (adapterReserved) liveStorage -= 256; } }
            if (position() - start != EncryptedStreamLength(group.Content?.Bytes ?? 0)) throw new InvalidOperationException("Group content plan mismatch.");
            emit("\nendstream\nendobj\n");
            if (position() - offsets[group.Object] != group.ObjectBytes) throw new InvalidOperationException("Group object inventory mismatch.");
            void Ciphertext(ReadOnlySpan<byte> bytes)
            {
                charge(bytes.Length);
                if (bytes.Length > outputLimit - position()) throw ContentLimit("MaxOutputBytes", "Save");
                if (bytes.Length > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "Save");
                lifetimeContentBytes += bytes.Length; destination.Write(bytes); advanceCompressed(bytes.Length);
            }
        }
        EmitPatternObjects(offsets, position, emit, destination, compression, outputLimit, fonts, images, charge, advanceCompressed, token, started, deadline, ref work);
    }

    private async ValueTask WriteTransparencyResourcesAsync(BlankAsyncWriter writer, DrawingSurface surface, SavedFont[] fonts, SavedImage[] images, int objectBase = 0, CopiedEmitFrame[]? frames = null)
    {
        var copied = (surface as Page)?.Copied?.Resources;
        await WriteAsyncLiteral(writer, "<<").ConfigureAwait(false);
        if (copied is not null)
        foreach (var entry in CopiedDereference(copied, writer.ChargeGeometry).Entries)
        {
            writer.ChargeGeometry(1); if (CopiedKey(entry.Name, "Font", writer.ChargeGeometry) || CopiedKey(entry.Name, "XObject", writer.ChargeGeometry) || CopiedKey(entry.Name, "ExtGState", writer.ChargeGeometry) || CopiedKey(entry.Name, "Pattern", writer.ChargeGeometry) || CopiedKey(entry.Name, "Shading", writer.ChargeGeometry) || CopiedKey(entry.Name, "ColorSpace", writer.ChargeGeometry) || CopiedKey(entry.Name, "Properties", writer.ChargeGeometry)) continue;
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteCopiedValueAsync(writer, entry.Value, objectBase, frames!, writer.ChargeGeometry).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " /Font <<").ConfigureAwait(false);
        if (copied is not null) await WriteOriginalFamilyAsync("Font").ConfigureAwait(false);
        for (var item = surface.Fonts; item is not null; item = item.Next)
        {
            if (saveLinearization is not null)
            { await WriteLinearizationResourceAsync(writer, "F", item.Use.Id, item.ResourceKey, fonts[item.Use.Id - 1].FirstObject).ConfigureAwait(false); continue; }
            writer.ChargeGeometry(96); var length = FormatResourceReference(writer.Characters!, "F", item.Use.Id, item.ResourceKey, fonts[item.Use.Id - 1].FirstObject);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >> /XObject <<").ConfigureAwait(false);
        if (copied is not null) await WriteOriginalFamilyAsync("XObject").ConfigureAwait(false);
        if (surface is Page flattenedPage) await WriteFormFlattenXObjectsAsync(writer, flattenedPage, objectBase, frames!).ConfigureAwait(false);
        for (var item = surface.Images; item is not null; item = item.Next)
        {
            if (saveLinearization is not null)
            { await WriteLinearizationResourceAsync(writer, "Im", item.Use.Id, item.ResourceKey, images[item.Use.Id - 1].Object).ConfigureAwait(false); continue; }
            writer.ChargeGeometry(96); var length = FormatResourceReference(writer.Characters!, "Im", item.Use.Id, item.ResourceKey, images[item.Use.Id - 1].Object);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        for (var group = transparencyGroups; group is not null; group = group.Next)
        {
            writer.ChargeGeometry(1); if (!ScopeUses(surface.Content, group, null, writer.ChargeGeometry)) continue;
            var length = FormatColorPatternResource("TrG", group.Id, GroupResourceKey(surface.Content, group, writer.ChargeGeometry), group.Object, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >> /ExtGState <<").ConfigureAwait(false);
        if (copied is not null) await WriteOriginalFamilyAsync("ExtGState").ConfigureAwait(false);
        for (var state = transparencyStates; state is not null; state = state.Next)
        {
            writer.ChargeGeometry(1); if (!ScopeUses(surface.Content, null, state, writer.ChargeGeometry) && !ReferenceEquals((surface as Page)?.StampTransparency, state)) continue;
            var length = FormatColorPatternResource("TrS", state.Id, state.ResourceKey, state.Object, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        await WritePatternResourcesAsync(writer, surface, copied, objectBase, frames).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        async ValueTask WriteOriginalFamilyAsync(string family)
        {
            foreach (var entry in CopiedResourceEntries(copied!, family, writer.ChargeGeometry))
            {
                writer.ChargeGeometry(1); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteCopiedValueAsync(writer, entry.Value, objectBase, frames!, writer.ChargeGeometry).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask WriteTransparencyObjectsAsync(BlankAsyncWriter writer, long[] offsets, SavedFont[] fonts, SavedImage[] images, PdfContentCompression compression)
    {
        for (var state = transparencyStates; state is not null; state = state.Next)
        {
            writer.ChargeGeometry(1); if (!state.Used) continue;
            offsets[state.Object] = writer.BytesWritten; var length = FormatTransparencyState(state, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            if(state.SvgDash is { } dash)
            {
                offsets[state.SvgDashObject]=writer.BytesWritten;length=FormatColorPatternObject(writer.Characters!,0,state.SvgDashObject,writer.BytesWritten);
                length=Append(writer.Characters!,length," 0 obj\n[[");
                await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,length))).ConfigureAwait(false);
                foreach(decimal value in dash)
                {
                    writer.ChargeGeometry(64);length=Scalar(value,writer.Characters!);writer.Characters![length++]=' ';
                    await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,length))).ConfigureAwait(false);
                }
                length=Append(writer.Characters!,0,"] ");length+=Scalar(state.SvgDashPhase,writer.Characters.AsSpan(length));
                length=Append(writer.Characters!,length,"]\nendobj\n");
                await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,length))).ConfigureAwait(false);
            }
        }
        for (var mask = softMasks; mask is not null; mask = mask.Next)
        {
            writer.ChargeGeometry(1); if (!mask.Used) continue;
            offsets[mask.Object] = writer.BytesWritten; var length = FormatMaskDefinition(mask, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        for (var group = transparencyGroups; group is not null; group = group.Next)
        {
            writer.ChargeGeometry(1); if (!group.Used) continue;
            offsets[group.Object] = writer.BytesWritten; var length = FormatGroupHeader(group, writer.Characters!, compression, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            await WriteTransparencyResourcesAsync(writer, group, fonts, images).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>\nstream\n").ConfigureAwait(false);
            var start = writer.BytesWritten;
            AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
            const long iteratorStorage = 8192;
            bool iteratorReserved = false;
            try
            {
            encrypted = await BeginEncryptedStreamAsync(group.Content?.Bytes ?? 0, writer).ConfigureAwait(false);
            if (group.Content is { } content)
            {
                if (compression == PdfContentCompression.Flate)
                {
                    var encoded = await EncodeAsyncTextContent(writer, content, allowImages: true, output: encrypted).ConfigureAwait(false);
                    if (encoded.Bytes != content.Bytes || encoded.Trailer != content.EncodedTrailer) throw new InvalidOperationException("Group compression plan mismatch.");
                }
                else if (encrypted is not null)
                {
                    writer.ChargeGeometry(iteratorStorage);
                    RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, iteratorStorage, "MaxAccountedStorageBytes", "SaveAsync");
                    liveStorage += iteratorStorage; iteratorReserved = true;
                    foreach (var fragment in PatternScopeAuthoredFragments(content, writer.ChargeGeometry))
                        await encrypted.TextAsync(fragment.AsMemory()).ConfigureAwait(false);
                }
                else
                {
                    for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                    for (var i = 0; i < chunk.Count; i++)
                    {
                        writer.ChargeGeometry(1); var command = chunk.Commands[i];
                        if (command.Operator is VectorOperator.Text or VectorOperator.Paragraph) { await WriteAsyncTextCommand(writer, command).ConfigureAwait(false); continue; }
                        var count = command.Operator == VectorOperator.Image ? FormatImageCommand(command, writer.Characters!) : FormatCommand(command, writer.Characters!);
                        writer.ChargeGeometry(count);
                        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
                    }
                }
            }
            if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
            }
            catch (Exception error) { primary = error; throw; }
            finally { try { encrypted?.Dispose(primary); } finally { if (iteratorReserved) liveStorage -= iteratorStorage; } }
            if (writer.BytesWritten - start != EncryptedStreamLength(group.Content?.Bytes ?? 0)) throw new InvalidOperationException("Group content plan mismatch.");
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            if (writer.BytesWritten - offsets[group.Object] != group.ObjectBytes) throw new InvalidOperationException("Group object inventory mismatch.");
        }
        await WritePatternObjectsAsync(writer, offsets, fonts, images, compression).ConfigureAwait(false);
    }
}
