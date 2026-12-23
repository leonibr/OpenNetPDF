namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct SavedImage(ImageUse Use, int Object, bool Compressed = false,
        long ColorLength = 0, uint ColorTrailer = 0, long AlphaLength = 0, uint AlphaTrailer = 0);

    private void EmitImageCommand(VectorCommand command, TextFragment emit, ref long work, string operation = "Save")
    {
        ChargeContentWork(256, ref work, operation);
        Span<char> buffer = stackalloc char[256];
        var length = FormatImageCommand(command, buffer); emit(buffer[..length]);
    }

    private static int FormatImageCommand(VectorCommand command, Span<char> buffer)
    {
        var length = Append(buffer, 0, "q\n"); length += Scalar(command.X2, buffer[length..]);
        length = Append(buffer, length, " 0 0 "); length += Scalar(command.Y2, buffer[length..]);
        length = Append(buffer, length, " "); length += Scalar(command.X, buffer[length..]);
        length = Append(buffer, length, " "); length += Scalar(command.Y, buffer[length..]);
        length = Append(buffer, length, " cm\n");
        if (command.Operator == VectorOperator.ImageState) return Append(buffer, length, "Q\n");
        length = Append(buffer, length, "/");
        if (command.ResourceKey is { } key) length = Append(buffer, length, key);
        else { length = Append(buffer, length, "Im"); length = AppendNumber(buffer, length, command.Image!.Id); }
        length = Append(buffer, length, " Do\nQ\n"); return length;
    }

    private void EmitImageObject(SavedImage saved, long[]? offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge, string operation = "Save")
    {
        if(OptimizationImageAlias(saved))return;
        var image = saved.Use.Image;
        if (LossyReplacement(image) is { } replacement)
        { EmitLossyImageObject(saved, replacement, offsets, position, emit, raw, charge, operation); return; }
        if (image.IsPng)
        {
            EmitPlane(false);
            if (image.HasAlpha) EmitPlane(true);
            return;
        }
        if (image.Length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", operation);
        charge(256);
        Span<char> buffer = stackalloc char[512];
        if (offsets is not null) offsets[saved.Object] = position();
        var length = FormatImageObject(saved, buffer, out var imageSlots);
        if (offsets is not null) RecordLinearizationImageHeader(imageSlots, position());
        emit(buffer[..length]);
        charge(1024); Span<byte> copy = stackalloc byte[1024];
        EncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            encrypted = BeginEncryptedStream(image.Length, raw);
            var encoded = image.Encoded[..image.Length];
            for (var at = 0; at < encoded.Length;)
            {
                var count = Math.Min(1024, encoded.Length - at);
                charge(count); encoded.Slice(at, count).CopyTo(copy);
                if (encrypted is null) raw(copy[..count]); else encrypted.Write(copy[..count]); at += count;
            }
            encrypted?.Complete(); encrypted?.Dispose(); encrypted = null;
            emit("\nendstream\nendobj\n");
            if (image.HasGlobals)
            {
                if (image.GlobalsLength > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", operation);
                charge(128);
                if (offsets is not null) offsets[saved.Object + 1] = position();
                length = FormatImageGlobalsObject(saved, buffer, out var globalsSlots);
                if (offsets is not null) RecordLinearizationImageHeader(globalsSlots, position());
                emit(buffer[..length]);
                encrypted = BeginEncryptedStream(image.GlobalsLength, raw);
                var globals = image.Globals.Span[..image.GlobalsLength];
                for (var at = 0; at < globals.Length;)
                {
                    var count = Math.Min(1024, globals.Length - at); charge(count);
                    globals.Slice(at, count).CopyTo(copy);
                    if (encrypted is null) raw(copy[..count]); else encrypted.Write(copy[..count]); at += count;
                }
                encrypted?.Complete(); encrypted?.Dispose(); encrypted = null;
                emit("\nendstream\nendobj\n");
            }
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { encrypted?.Dispose(primary); } finally { copy.Clear(); } }

        void EmitPlane(bool mask)
        {
            charge(1024); Span<char> header = stackalloc char[1024];
            if (offsets is not null) offsets[saved.Object + (mask ? 1 : 0)] = position();
            int planeHeaderLength = FormatPngObject(saved, mask, header, out var planeSlots);
            if (offsets is not null) RecordLinearizationImageHeader(planeSlots, position());
            emit(header[..planeHeaderLength]);
            var plane = mask ? image.Alpha : image.Payload;
            var bytes = saved.Compressed ? (mask ? saved.AlphaLength : saved.ColorLength) : plane.Length;
            EncryptedStreamScope? planeEncrypted = null; Exception? planePrimary = null;
            charge(2048); Span<byte> scratch = stackalloc byte[1024]; scratch.Clear();
            try
            {
                planeEncrypted = BeginEncryptedStream(bytes, raw);
                ByteFragment output = planeEncrypted is null ? raw : planeEncrypted.Write;
                if (saved.Compressed && offsets is not null)
                {
                    var encoded = EncodeImagePlane(plane, output, charge, operation);
                    if (encoded.Bytes != bytes || encoded.Trailer != (mask ? saved.AlphaTrailer : saved.ColorTrailer))
                        throw new InvalidOperationException("Image formatting length mismatch.");
                }
                else for (long at=0; at<bytes;)
                {
                    var count=(int)Math.Min(1024,bytes-at); charge(count);
                    if (!saved.Compressed) plane.Span.Slice((int)at,count).CopyTo(scratch);
                    output(scratch[..count]); at+=count;
                }
                planeEncrypted?.Complete();
            }
            catch (Exception error) { planePrimary = error; throw; }
            finally { try { planeEncrypted?.Dispose(planePrimary); } finally { scratch.Clear(); } }
            emit("\nendstream\nendobj\n");
        }
    }

    private int FormatPngObject(SavedImage saved, bool mask, Span<char> buffer, LossyImageReplacement? replacement = null)
        => FormatPngObject(saved, mask, buffer, out _, replacement);

    private int FormatPngObject(SavedImage saved, bool mask, Span<char> buffer,
        out LinearizationImageHeaderSlots slots, LossyImageReplacement? replacement = null)
    {
        int number=saved.Object+(mask?1:0);slots=new(number);
        var image=saved.Use.Image; var length=AppendNumber(buffer,0,number,saveLinearization is null?null:"D10");
        length=Append(buffer,length," 0 obj\n<< /Type /XObject /Subtype /Image /Width ");
        length=AppendNumber(buffer,length,replacement?.Width??image.PixelWidth); length=Append(buffer,length," /Height ");
        length=AppendNumber(buffer,length,replacement?.Height??image.PixelHeight); length=Append(buffer,length," /BitsPerComponent "); length=AppendNumber(buffer,length,mask?image.AlphaPrecision:image.Precision);
        length=Append(buffer,length," /ColorSpace ");
        int colorOffset=length;
        length=mask?Append(buffer,length,"/DeviceGray"):FormatImageColorSpace(image,buffer,length);
        if(!mask) length=FormatImageColorMetadata(image,buffer,length);
        int optionalOffset=length;
        if(!mask) length=AppendOptionalObjectReference(buffer,length,image.OptionalContentIdentity,record:false);
        if(!mask) slots=LinearizationImageMetadataSlots(image,slots,colorOffset,optionalOffset);
        if(!mask) length=AppendStructureObjectParent(buffer,length,image);
        if(!mask && image.HasAlpha)
        {
            length=Append(buffer,length," /SMask ");
            slots=slots with{ReferenceOffset=length,ReferenceTarget=saved.Object+1};
            length=AppendNumber(buffer,length,saved.Object+1,saveLinearization is null?null:"D10");
            length=Append(buffer,length," 0 R");
        }
        if(saved.Compressed) length=Append(buffer,length," /Filter /FlateDecode");
        length=Append(buffer,length," /Length "); length=AppendNumber(buffer,length,EncryptedStreamLength(mask?saved.AlphaLength:saved.ColorLength));
        return Append(buffer,length," >>\nstream\n");
    }
    private int FormatImageObject(SavedImage saved, Span<char> buffer)
        => FormatImageObject(saved, buffer, out _);

    private int FormatImageObject(SavedImage saved, Span<char> buffer, out LinearizationImageHeaderSlots slots)
    {
        slots=new(saved.Object);
        var image = saved.Use.Image;
        var length = AppendNumber(buffer, 0, saved.Object, saveLinearization is null?null:"D10");
        length = Append(buffer, length, " 0 obj\n<< /Type /XObject /Subtype /Image /Width ");
        length = AppendNumber(buffer, length, image.PixelWidth);
        length = Append(buffer, length, " /Height "); length = AppendNumber(buffer, length, image.PixelHeight);
        length = Append(buffer, length, " /BitsPerComponent "); length = AppendNumber(buffer, length, image.Precision);
        length = Append(buffer, length, " /ColorSpace ");
        int colorOffset = length;
        length = FormatImageColorSpace(image, buffer, length);
        length = FormatImageColorMetadata(image, buffer, length);
        int optionalOffset = length;
        length = AppendOptionalObjectReference(buffer, length, image.OptionalContentIdentity, record: false);
        slots = LinearizationImageMetadataSlots(image, slots, colorOffset, optionalOffset);
        length = AppendStructureObjectParent(buffer,length,image);
        if (image.Kind == PdfImageKind.Jbig2)
        {
            length = Append(buffer, length, " /Filter /JBIG2Decode");
            if (image.HasGlobals)
            {
                length = Append(buffer, length, " /DecodeParms << /JBIG2Globals ");
                slots=slots with{ReferenceOffset=length,ReferenceTarget=saved.Object+1};
                length = AppendNumber(buffer, length, saved.Object + 1, saveLinearization is null?null:"D10");
                length = Append(buffer, length, " 0 R >>");
            }
            length = Append(buffer, length, " /Length "); length = AppendNumber(buffer, length, EncryptedStreamLength(image.Length));
            return Append(buffer, length, " >>\nstream\n");
        }
        if (image.Kind == PdfImageKind.Jpeg2000)
        {
            length = Append(buffer, length, " /Filter /JPXDecode");
            if (image.EmbeddedAlpha) length = Append(buffer, length, " /SMaskInData 1");
            length = Append(buffer, length, " /Length "); length = AppendNumber(buffer, length, EncryptedStreamLength(image.Length));
            return Append(buffer, length, " >>\nstream\n");
        }
        if (image.Kind == PdfImageKind.Ccitt)
        {
            var fax = image.Fax ?? throw new InvalidOperationException("Fax parameters are missing.");
            length = Append(buffer, length, " /Filter /CCITTFaxDecode /DecodeParms << /K ");
            length = AppendNumber(buffer, length, fax.K);
            length = Append(buffer, length, " /Columns "); length = AppendNumber(buffer, length, fax.Columns);
            length = Append(buffer, length, " /Rows "); length = AppendNumber(buffer, length, fax.Rows);
            length = Append(buffer, length, fax.EndOfLine ? " /EndOfLine true" : " /EndOfLine false");
            length = Append(buffer, length, fax.EncodedByteAlign ? " /EncodedByteAlign true" : " /EncodedByteAlign false");
            length = Append(buffer, length, fax.EndOfBlock ? " /EndOfBlock true" : " /EndOfBlock false");
            length = Append(buffer, length, fax.BlackIs1 ? " /BlackIs1 true >> /Decode [1 0]" : " /BlackIs1 false >>");
            length = Append(buffer, length, " /Length "); length = AppendNumber(buffer, length, EncryptedStreamLength(image.Length));
            return Append(buffer, length, " >>\nstream\n");
        }
        if (image.Kind != PdfImageKind.Jpeg) throw new InvalidOperationException("Unknown frozen image encoding.");
        length = Append(buffer, length, " /Filter /DCTDecode /DecodeParms << /ColorTransform ");
        length = AppendNumber(buffer, length, image.ColorTransform);
        length = Append(buffer, length, " >> /Length "); length = AppendNumber(buffer, length, EncryptedStreamLength(image.Length));
        length = Append(buffer, length, " >>\nstream\n"); return length;
    }

    private int FormatImageGlobalsObject(SavedImage saved, Span<char> buffer)
        => FormatImageGlobalsObject(saved, buffer, out _);

    private int FormatImageGlobalsObject(SavedImage saved, Span<char> buffer, out LinearizationImageHeaderSlots slots)
    {
        slots=new(saved.Object+1);
        var length = AppendNumber(buffer, 0, saved.Object + 1, saveLinearization is null?null:"D10");
        length = Append(buffer, length, " 0 obj\n<< /Length ");
        length = AppendNumber(buffer, length, EncryptedStreamLength(saved.Use.Image.GlobalsLength));
        return Append(buffer, length, " >>\nstream\n");
    }

    private int FormatImageColorSpace(PdfImage image, Span<char> buffer, int length)
        => image.ColorSpaceIdentity is ColorSpaceDefinition definition
            ? FormatColorPatternSpace(definition, buffer, length, null)
            : Append(buffer, length, image.Components == 1 ? "/DeviceGray" : image.Components == 3 ? "/DeviceRGB" : "/DeviceCMYK");

    private static int FormatImageColorMetadata(PdfImage image, Span<char> buffer, int length)
    {
        if (image.Decode.Length != 0) length = ColorArray(buffer, length, " /Decode", image.Decode);
        if (image.Interpolate) length = Append(buffer, length, " /Interpolate true");
        if (image.Intent is { } intent) length = Append(buffer, length, intent switch
        {
            PdfRenderingIntent.RelativeColorimetric => " /Intent /RelativeColorimetric",
            PdfRenderingIntent.AbsoluteColorimetric => " /Intent /AbsoluteColorimetric",
            PdfRenderingIntent.Perceptual => " /Intent /Perceptual",
            _ => " /Intent /Saturation"
        });
        return length;
    }

}
