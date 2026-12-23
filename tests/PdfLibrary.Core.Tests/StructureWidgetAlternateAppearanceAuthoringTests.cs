using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureWidgetAlternateAppearanceAuthoringTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SetFormReplacementRetiresOldTaggedAppearanceDomainsAndAllowsExplicitReassociation(bool rollover, bool down)
    {
        using var builder=PreparedForRemoval(rollover,down,out var form,out int widgetIndex);
        builder.AssociateStructureAnnotation(form,0,widgetIndex,TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form,0,widgetIndex,TestContext.Current.CancellationToken);
        if(rollover)builder.AssociateStructureWidgetAlternateAppearance(form,0,widgetIndex,
            PdfStructureAppearanceKind.Rollover,TestContext.Current.CancellationToken);
        if(down)builder.AssociateStructureWidgetAlternateAppearance(form,0,widgetIndex,
            PdfStructureAppearanceKind.Down,TestContext.Current.CancellationToken);
        builder.SetForm(PushButtonDefinition(rollover,down),TestContext.Current.CancellationToken);

        var afterReplacement=builder.GetStructure(TestContext.Current.CancellationToken)!;
        var formInfo=Assert.Single(Assert.Single(afterReplacement.RootElements).Children.OfType<PdfStructureElementInfo>());
        Assert.Equal(new[]{typeof(PdfStructureObjectReferenceInfo)},
            formInfo.Children.Select(child=>child.GetType()));
        var replacementWidget=Assert.Single(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>());
        var objr=Assert.Single(formInfo.Children.OfType<PdfStructureObjectReferenceInfo>());
        Assert.Equal(replacementWidget.Index,objr.AnnotationIndex);
        Assert.Empty(Marked(afterReplacement));

        builder.RegenerateFormAppearances(cancellationToken:TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form,0,replacementWidget.Index,TestContext.Current.CancellationToken);
        if(rollover)builder.AssociateStructureWidgetAlternateAppearance(form,0,replacementWidget.Index,
            PdfStructureAppearanceKind.Rollover,TestContext.Current.CancellationToken);
        if(down)builder.AssociateStructureWidgetAlternateAppearance(form,0,replacementWidget.Index,
            PdfStructureAppearanceKind.Down,TestContext.Current.CancellationToken);
        var expected=ExpectedScaleKinds(rollover,down);
        AssertKinds(builder.GetStructure(TestContext.Current.CancellationToken),expected);

        using var output=new MemoryStream();builder.Save(output,cancellationToken:TestContext.Current.CancellationToken);
        output.Position=0;using var reopened=PdfDocument.Open(output,new PdfOpenOptions{LeaveOpen=true},
            TestContext.Current.CancellationToken);
        AssertKinds(reopened.GetStructure(TestContext.Current.CancellationToken),expected);
        var reopenedForm=Assert.Single(Assert.Single(reopened.GetStructure(TestContext.Current.CancellationToken)!
            .RootElements).Children.OfType<PdfStructureElementInfo>());
        Assert.Single(reopenedForm.Children.OfType<PdfStructureObjectReferenceInfo>());
    }

    [Fact]
    public void SetFormReplacementRefusesAnUnassociatedPresentAlternateAtomically()
    {
        using var builder=PreparedForRemoval(rollover:true,down:true,out var form,out int widgetIndex);
        builder.AssociateStructureAnnotation(form,0,widgetIndex,TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form,0,widgetIndex,TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form,0,widgetIndex,
            PdfStructureAppearanceKind.Rollover,TestContext.Current.CancellationToken);
        var beforeStructure=builder.GetStructure(TestContext.Current.CancellationToken)!;
        var beforeForm=Assert.Single(Assert.Single(beforeStructure.RootElements).Children.OfType<PdfStructureElementInfo>());
        var beforeWidget=Assert.Single(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>());
        var beforeKinds=Marked(beforeStructure).Select(item=>item.AppearanceKind).ToArray();

        var error=Assert.Throws<PdfException>(()=>builder.SetForm(PushButtonDefinition(rollover:true,down:true),
            TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature",error.Code);Assert.Equal("PDF-041",error.FeatureId);
        var afterStructure=builder.GetStructure(TestContext.Current.CancellationToken)!;
        var afterForm=Assert.Single(Assert.Single(afterStructure.RootElements).Children.OfType<PdfStructureElementInfo>());
        Assert.Equal(beforeKinds,Marked(afterStructure).Select(item=>item.AppearanceKind));
        Assert.Equal(beforeForm.Children.Select(ChildIdentity),afterForm.Children.Select(ChildIdentity));
        Assert.Equal(beforeWidget.Rectangle,Assert.Single(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Rectangle);

        static string ChildIdentity(PdfStructureItem item)=>item switch
        {
            PdfStructureObjectReferenceInfo reference=>$"OBJR:{reference.Kind}:{reference.AnnotationIndex}",
            PdfStructureMarkedContentInfo marked=>$"MCR:{marked.AppearanceKind}:{marked.StreamIndex}",
            PdfStructureElementInfo element=>$"ELEMENT:{element.ResolvedStandardRole}",
            _=>item.GetType().Name
        };
    }

    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SetFormNullRemovesEveryTaggedGeneratedWidgetAppearanceDomain(bool rollover, bool down)
    {
        using var builder=PreparedForRemoval(rollover,down,out var form,out int widgetIndex);
        builder.AssociateStructureAnnotation(form,0,widgetIndex,TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form,0,widgetIndex,TestContext.Current.CancellationToken);
        if(rollover)builder.AssociateStructureWidgetAlternateAppearance(form,0,widgetIndex,
            PdfStructureAppearanceKind.Rollover,TestContext.Current.CancellationToken);
        if(down)builder.AssociateStructureWidgetAlternateAppearance(form,0,widgetIndex,
            PdfStructureAppearanceKind.Down,TestContext.Current.CancellationToken);
        builder.AddStructureElement(new("Span"),form,TestContext.Current.CancellationToken);

        builder.SetForm(null,TestContext.Current.CancellationToken);

        var formElement=Assert.Single(Assert.Single(builder.GetStructure(TestContext.Current.CancellationToken)!
            .RootElements).Children.OfType<PdfStructureElementInfo>().Where(item=>item.ResolvedStandardRole=="Form"));
        Assert.Equal("Span",Assert.Single(formElement.Children.OfType<PdfStructureElementInfo>()).ResolvedStandardRole);
        Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Empty(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items);
        using var output=new MemoryStream();builder.Save(output,cancellationToken:TestContext.Current.CancellationToken);
        output.Position=0;using var reopened=PdfDocument.Open(output,
            new PdfOpenOptions{LeaveOpen=true},TestContext.Current.CancellationToken);
        var reopenedForm=Assert.Single(Assert.Single(reopened.GetStructure(TestContext.Current.CancellationToken)!
            .RootElements).Children.OfType<PdfStructureElementInfo>().Where(item=>item.ResolvedStandardRole=="Form"));
        Assert.Equal("Span",Assert.Single(reopenedForm.Children.OfType<PdfStructureElementInfo>()).ResolvedStandardRole);
        Assert.Empty(Marked(reopened.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Empty(reopened.GetAnnotations(0,TestContext.Current.CancellationToken).Items);
    }

    [Fact]
    public void SetFormNullRefusesAnUnassociatedPresentAlternateAtomically()
    {
        using var builder=PreparedForRemoval(rollover:true,down:true,out var form,out int widgetIndex);
        builder.AssociateStructureAnnotation(form,0,widgetIndex,TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form,0,widgetIndex,TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form,0,widgetIndex,
            PdfStructureAppearanceKind.Rollover,TestContext.Current.CancellationToken);
        var beforeKinds=Marked(builder.GetStructure(TestContext.Current.CancellationToken))
            .Select(item=>item.AppearanceKind).ToArray();
        var beforeWidget=Assert.Single(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>());

        var error=Assert.Throws<PdfException>(()=>builder.SetForm(null,TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature",error.Code);Assert.Equal("PDF-041",error.FeatureId);
        Assert.Equal(beforeKinds,Marked(builder.GetStructure(TestContext.Current.CancellationToken))
            .Select(item=>item.AppearanceKind));
        Assert.Equal(beforeWidget.Rectangle,Assert.Single(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Rectangle);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ScaleContentPreservesGeneratedWidgetAppearanceDomains(bool rollover, bool down)
    {
        using var builder = PreparedForScale(rollover, down, out var form, out int widgetIndex);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        if (rollover)
            builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
                PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken);
        if (down)
            builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
                PdfStructureAppearanceKind.Down, TestContext.Current.CancellationToken);

        var kinds = ExpectedScaleKinds(rollover, down);
        AssertScaleStructure(builder.GetStructure(TestContext.Current.CancellationToken), kinds);
        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent, TestContext.Current.CancellationToken);
        AssertScaleStructure(builder.GetStructure(TestContext.Current.CancellationToken), kinds);
        Assert.Equal(new PdfPageBox(20, 325, 160, 345),
            Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>()).Rectangle);

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertScaleStructure(reopened.GetStructure(TestContext.Current.CancellationToken), kinds);
        Assert.Equal(new PdfPageBox(20, 325, 160, 345),
            Assert.Single(reopened.GetAnnotations(0, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>()).Rectangle);
    }

    [Fact]
    public void ScaleContentRefusesNamedStateNormalAppearanceWithoutChangingWidgetOrStructure()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.SetForm(new([new PdfCheckBoxFieldDefinition("structure.scale-state",
            [new(new PdfFormWidgetDefinition(0, new(40, 650, 80, 690)), "Enabled")]) { Value = "Enabled" }]),
            TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormCheckBoxUpdate("structure.scale-state", "Enabled")],
            cancellationToken: TestContext.Current.CancellationToken);
        int widgetIndex = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Index;
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        var beforeRect = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Rectangle;
        var beforeKinds = Marked(builder.GetStructure(TestContext.Current.CancellationToken))
            .Select(item => item.AppearanceKind!.Value).ToArray();

        var error = Assert.Throws<PdfException>(() => builder.ResizePage(0, new(306, 396),
            PdfPageResizeMode.ScaleContent, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.Equal(beforeRect, Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Rectangle);
        Assert.Equal(beforeKinds, Marked(builder.GetStructure(TestContext.Current.CancellationToken))
            .Select(item => item.AppearanceKind!.Value));
    }

    [Fact]
    public void ScaleContentRefusesPresentUntaggedAlternateWithoutChangingWidgetOrStructure()
    {
        using var builder = PreparedForScale(rollover: true, down: false, out var form, out int widgetIndex);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        var beforeRect = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Rectangle;
        var beforeKinds = Marked(builder.GetStructure(TestContext.Current.CancellationToken))
            .Select(item => item.AppearanceKind!.Value).ToArray();

        var error = Assert.Throws<PdfException>(() => builder.ResizePage(0, new(306, 396),
            PdfPageResizeMode.ScaleContent, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.Equal(beforeRect, Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Rectangle);
        Assert.Equal(beforeKinds, Marked(builder.GetStructure(TestContext.Current.CancellationToken))
            .Select(item => item.AppearanceKind!.Value));
    }

    [Fact]
    public void RolloverAndDownRemainDistinctAndRemapAcrossRegenerationSaveAndReopen()
    {
        using var builder = Prepared(includeAlternates: true, out var form, out int widgetIndex);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
            PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
            PdfStructureAppearanceKind.Down, TestContext.Current.CancellationToken);
        AssertKinds(builder.GetStructure(TestContext.Current.CancellationToken),
            PdfStructureAppearanceKind.Rollover, PdfStructureAppearanceKind.Down);

        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        AssertKinds(builder.GetStructure(TestContext.Current.CancellationToken),
            PdfStructureAppearanceKind.Rollover, PdfStructureAppearanceKind.Down);
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        builder.Save(first, cancellationToken: TestContext.Current.CancellationToken);
        builder.Save(second, cancellationToken: TestContext.Current.CancellationToken);
        second.Position = 0;
        using var reopened = PdfDocument.Open(second, new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertKinds(reopened.GetStructure(TestContext.Current.CancellationToken),
            PdfStructureAppearanceKind.Rollover, PdfStructureAppearanceKind.Down);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void NormalAssociationCanFollowEitherAlternateKindWithoutChangingTheObjrFirstOrder()
    {
        using var builder = Prepared(includeAlternates: true, out var form, out int widgetIndex);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
            PdfStructureAppearanceKind.Down, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
            PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        var structure = builder.GetStructure(TestContext.Current.CancellationToken)!;
        AssertKinds(structure, PdfStructureAppearanceKind.Down, PdfStructureAppearanceKind.Rollover,
            PdfStructureAppearanceKind.Normal);
        var formElement = Assert.Single(structure.RootElements).Children.OfType<PdfStructureElementInfo>().Single();
        Assert.IsType<PdfStructureObjectReferenceInfo>(formElement.Children[0]);
    }

    [Fact]
    public void DuplicateOrUnsupportedAlternateAssociationsRefuseWithoutChangingStructure()
    {
        using var builder = Prepared(includeAlternates: true, out var form, out int widgetIndex);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetAlternateAppearance(form, 0, widgetIndex,
            PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widgetIndex, PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widgetIndex, PdfStructureAppearanceKind.Normal, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widgetIndex, (PdfStructureAppearanceKind)99, TestContext.Current.CancellationToken));
        AssertKinds(builder.GetStructure(TestContext.Current.CancellationToken), PdfStructureAppearanceKind.Rollover);

        var removal = Assert.Throws<PdfException>(() => builder.SetForm(null, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", removal.Code);
        Assert.Equal("PDF-041", removal.FeatureId);
        AssertKinds(builder.GetStructure(TestContext.Current.CancellationToken), PdfStructureAppearanceKind.Rollover);
    }

    [Fact]
    public void WrongRoleOrMissingWidgetObjrAndCancellationLeaveTheStructureUnchanged()
    {
        using var builder = Prepared(true, out var form, out int widgetIndex);
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
        var wrongRole = builder.AddStructureElement(new("Div") { Language = "en" }, null, TestContext.Current.CancellationToken);
        Assert.Throws<ArgumentException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            wrongRole, 0, widgetIndex, PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken));
        var missingOwner = builder.AddStructureElement(new("Form") { Language = "en" }, null, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            missingOwner, 0, widgetIndex, PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widgetIndex, PdfStructureAppearanceKind.Rollover, cancelled.Token));
        Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void WidgetObjrForAnotherWidgetDoesNotAuthorizeAlternateAppearanceAssociation()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.SetForm(new([new PdfPushButtonFieldDefinition("structure.two-widgets")
        {
            Widgets =
            [
                new(0, new(40, 650, 120, 690)) { Caption = "", RolloverCaption = "" },
                new(0, new(140, 650, 220, 690)) { Caption = "", RolloverCaption = "" }
            ]
        }]), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        var widgets = builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>().ToArray();
        Assert.Equal(2, widgets.Length);
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widgets[0].Index, TestContext.Current.CancellationToken);

        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widgets[1].Index, PdfStructureAppearanceKind.Rollover,
            TestContext.Current.CancellationToken));
        Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void MissingDownSlotUsesTheFixedProfileBoundaryWithoutAddingAnMcr()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.SetForm(new([new PdfPushButtonFieldDefinition("structure.rollover-only")
        {
            Widgets = [new(0, new(40, 650, 320, 690)) { Caption = "", RolloverCaption = "" }]
        }]), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        int widget = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Index;
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widget, TestContext.Current.CancellationToken);

        var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widget, PdfStructureAppearanceKind.Down, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
        Assert.Equal("I66-110-widget-alternate-appearance-profile", error.Data["PdfLibrary.UnsupportedBoundary"]);
        Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void ParentTreeQuotaRefusesAlternateAssociationWithoutAddingAnMcr()
    {
        using var builder = Prepared(true, out var form, out int widgetIndex,
            new PdfBuildOptions { MaxStructureParentTreeEntries = 2 });
        builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);

        var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetAlternateAppearance(
            form, 0, widgetIndex, PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxStructureParentTreeEntries", error.LimitName);
        Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void MissingAlternateSlotUsesTheFixedProfileBoundaryAndQuotaRefusalIsAtomic()
    {
        using (var builder = Prepared(includeAlternates: false, out var form, out int widgetIndex))
        {
            builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
            var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetAlternateAppearance(
                form, 0, widgetIndex, PdfStructureAppearanceKind.Rollover, TestContext.Current.CancellationToken));
            Assert.Equal("UnsupportedFeature", error.Code);
            Assert.Equal("PDF-055", error.FeatureId);
            Assert.Equal("I66-110-widget-alternate-appearance-profile", error.Data["PdfLibrary.UnsupportedBoundary"]);
            Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
        }

        using (var builder = PdfDocumentBuilder.Create())
        {
            builder.AddPage(new(612, 792));
            builder.SetForm(new([new PdfCheckBoxFieldDefinition("structure.checkbox",
                [new(new PdfFormWidgetDefinition(0, new(40, 650, 80, 690)), "Enabled")])]),
                TestContext.Current.CancellationToken);
            builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
            int widget = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>()).Index;
            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
            var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
            builder.AssociateStructureAnnotation(form, 0, widget, TestContext.Current.CancellationToken);
            var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetAlternateAppearance(
                form, 0, widget, PdfStructureAppearanceKind.Down, TestContext.Current.CancellationToken));
            Assert.Equal("I66-110-widget-alternate-appearance-profile", error.Data["PdfLibrary.UnsupportedBoundary"]);
        }

        using (var builder = Prepared(true, out var form, out int widgetIndex,
            new PdfBuildOptions { MaxStructureContentItems = 2 }))
        {
            builder.AssociateStructureAnnotation(form, 0, widgetIndex, TestContext.Current.CancellationToken);
            var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetAlternateAppearance(
                form, 0, widgetIndex, PdfStructureAppearanceKind.Down, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxStructureContentItems", error.LimitName);
            Assert.Empty(Marked(builder.GetStructure(TestContext.Current.CancellationToken)));
        }
    }

    private static PdfDocumentBuilder Prepared(bool includeAlternates, out PdfStructureElement form,
        out int widgetIndex, PdfBuildOptions? options = null)
    {
        var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(612, 792));
        var widget = new PdfFormWidgetDefinition(0, new(40, 650, 320, 690))
        {
            Caption = "",
            RolloverCaption = includeAlternates ? "" : null,
            DownCaption = includeAlternates ? "" : null
        };
        builder.SetForm(new([new PdfPushButtonFieldDefinition("structure.pushbutton") { Widgets = [widget] }]),
            TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        var annotation = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        widgetIndex = annotation.Index;
        return builder;
    }

    private static PdfDocumentBuilder PreparedForScale(bool rollover, bool down,
        out PdfStructureElement form, out int widgetIndex)
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.SetForm(new([new PdfPushButtonFieldDefinition("structure.scale-pushbutton")
        {
            Widgets = [new(0, new(40, 650, 320, 690))
            {
                Caption = "",
                RolloverCaption = rollover ? "" : null,
                DownCaption = down ? "" : null
            }]
        }]), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        widgetIndex = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Index;
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        return builder;
    }

    private static PdfDocumentBuilder PreparedForRemoval(bool rollover,bool down,
        out PdfStructureElement form,out int widgetIndex)
    {
        var builder=PdfDocumentBuilder.Create();builder.AddPage(new(612,792));
        builder.SetForm(new([new PdfPushButtonFieldDefinition("structure.removal-pushbutton")
        {
            Widgets=[new(0,new(40,650,320,690)){Caption="",RolloverCaption=rollover?"":null,DownCaption=down?"":null}]
        }]),TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken:TestContext.Current.CancellationToken);
        widgetIndex=Assert.Single(builder.GetAnnotations(0,TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>()).Index;
        var root=builder.AddStructureElement(new("Document"){Language="en-GB"},null,TestContext.Current.CancellationToken);
        form=builder.AddStructureElement(new("Form"),root,TestContext.Current.CancellationToken);
        return builder;
    }

    private static PdfFormDefinition PushButtonDefinition(bool rollover,bool down)
        =>new([new PdfPushButtonFieldDefinition("structure.removal-pushbutton")
        {Widgets=[new(0,new(40,650,320,690)){Caption="",RolloverCaption=rollover?"":null,DownCaption=down?"":null}]}]);

    private static PdfStructureAppearanceKind[] ExpectedScaleKinds(bool rollover, bool down)
        => (rollover, down) switch
        {
            (true, true) => [PdfStructureAppearanceKind.Normal, PdfStructureAppearanceKind.Rollover,
                PdfStructureAppearanceKind.Down],
            (true, false) => [PdfStructureAppearanceKind.Normal, PdfStructureAppearanceKind.Rollover],
            (false, true) => [PdfStructureAppearanceKind.Normal, PdfStructureAppearanceKind.Down],
            _ => [PdfStructureAppearanceKind.Normal]
        };

    private static void AssertScaleStructure(PdfStructure? structure,
        PdfStructureAppearanceKind[] expectedKinds)
    {
        var marked = Marked(structure).ToArray();
        Assert.Equal(expectedKinds, marked.Select(item => item.AppearanceKind!.Value));
        Assert.Equal(expectedKinds.Length, marked.Select(item => item.StreamIndex).Distinct().Count());
        Assert.All(marked, item => Assert.Equal(0, item.MarkedContentId));
        Assert.All(marked, item => Assert.NotNull(item.AnnotationIndex));
    }

    private static void AssertKinds(PdfStructure? structure, params PdfStructureAppearanceKind[] expected)
    {
        var marked = Marked(structure).ToArray();
        Assert.Equal(expected, marked.Select(item => item.AppearanceKind!.Value));
        Assert.All(marked, item => Assert.Equal(0, item.MarkedContentId));
        Assert.Equal(expected.Length, marked.Select(item => item.StreamIndex).Distinct().Count());
        Assert.All(marked, item => Assert.NotNull(item.AnnotationIndex));
    }

    private static IEnumerable<PdfStructureMarkedContentInfo> Marked(PdfStructure? structure)
    {
        if (structure is null) yield break;
        foreach (var root in structure.RootElements)
            foreach (var item in Marked(root)) yield return item;
    }

    private static IEnumerable<PdfStructureMarkedContentInfo> Marked(PdfStructureElementInfo element)
    {
        foreach (var child in element.Children)
        {
            if (child is PdfStructureMarkedContentInfo marked) yield return marked;
            else if (child is PdfStructureElementInfo nested)
                foreach (var nestedMarked in Marked(nested)) yield return nestedMarked;
        }
    }
}
