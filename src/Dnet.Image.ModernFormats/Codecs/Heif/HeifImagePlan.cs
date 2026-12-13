// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeifImagePlan
{
    // The identity derivations that an image may go through: more than any writer nests, and a bound on the work that a
    // file can ask for with a few bytes
    private const int MaxDerivationDepth = 8;

    private readonly HeifCodecBinding _binding;

    private HeifImagePlan(HeifCodecBinding binding)
    {
        _binding = binding;
    }

    public Size Size { get; private set; }

    public Rectangle Crop { get; private set; }

    public ExifOrientation Orientation { get; private set; } = ExifOrientation.TopLeft;

    public HeifCodedImage Color { get; private set; } = null!;

    public HeifImageNode? Root { get; private set; }

    public int RootBitDepth { get; private set; }

    public HeifCodedImage? Alpha { get; private set; }

    public CicpColorDescription? Nclx { get; private set; }

    public (int Offset, int Length) IccProfile { get; private set; }

    public PixelAspectRatio? PixelAspectRatio { get; private set; }

    public ContentLightLevel? ContentLightLevel { get; private set; }

    public MasteringDisplayColorVolume? MasteringDisplay { get; private set; }

    public HeifItem? Exif { get; private set; }

    public HeifItem? Xmp { get; private set; }

    public bool HasAlpha => Alpha is not null || Root is not null;

    public bool IsPremultiplied { get; private set; }

    public int BitDepth => Root is not null ? RootBitDepth : Math.Max(Color.BitDepth, Alpha?.BitDepth ?? 0);

    public PixelFormat PixelFormat => Root is not null ? (RootBitDepth > 8 ? PixelFormat.Rgba64 : PixelFormat.Rgba32) : _binding.GetDefaultPixelFormat(Color.IsMonochrome, HasAlpha, BitDepth);

    public static HeifImagePlan Create(HeifCodecBinding binding, HeifMetaBox meta, ReadOnlySpan<byte> payload, ImageResourceLimits limits, CancellationToken cancellationToken, uint? itemId = null)
    {
        var primaryId = itemId ?? meta.PrimaryItemId ?? throw binding.Invalid("the file has no primary item.");
        if (!meta.Items.TryGetValue(primaryId, out var primary) || primary.Type is 0)
            throw itemId is null ? binding.Invalid("the primary item does not exist.") : binding.Invalid("the requested item does not exist.");

        var plan = new HeifImagePlan(binding);
        if (binding.Supports(HeifContainerFeatures.DerivedImages) && !HeifImageNode.IsDirect(binding, meta, primary))
        {
            plan.ReadTree(meta, payload, primary, limits, cancellationToken);
            return plan;
        }

        var derivations = new List<HeifCodedImage>();
        plan.Color = ResolveImage(binding, meta, payload, primary, limits, derivations);
        ReadTransforms(binding, payload, plan.Color, derivations, out var crop, out var orientation);
        plan.Crop = crop;
        plan.Size = new Size(crop.Width, crop.Height);
        plan.Orientation = orientation.ToExifOrientation();

        // The alpha plane is an auxiliary image of the primary item
        HeifItem? alphaItem = null;
        foreach (var reference in meta.References)
        {
            if (reference.Type is not HeifFormat.Auxl || !reference.ToItemIds.AsSpan().Contains(primaryId) || plan.Alpha is not null)
                continue;

            if (!meta.Items.TryGetValue(reference.FromItemId, out var auxiliary) || !IsAlphaAuxiliary(binding, meta, payload, auxiliary))
                continue;

            alphaItem = auxiliary;
            var alphaDerivations = new List<HeifCodedImage>();
            plan.Alpha = ResolveImage(binding, meta, payload, auxiliary, limits, alphaDerivations);
            if (plan.Alpha.Size != plan.Color.Size)
                throw binding.Unsupported($"The alpha plane of the {binding.Name} image does not have the size of the color image.", "alpha plane of a different size");

            // The alpha plane is presented as the color image: its transformations give the same samples the same places.
            // A coded image may also have an alpha plane that declares none, to which its own transformations apply (the
            // files of libavif before it copied them). That does not extend to a derived image: readers do not agree on
            // the samples of an untransformed alpha plane that a transformed derivation shows (some scale the plane to
            // the size of the derivation), so it must be transformed as the colors are
            var hasAlphaTransforms = plan.Alpha.Transforms.Count is not 0;
            foreach (var derivation in alphaDerivations)
            {
                hasAlphaTransforms |= derivation.Transforms.Count is not 0;
            }

            ReadTransforms(binding, payload, plan.Alpha, alphaDerivations, out var alphaCrop, out var alphaOrientation);
            if ((hasAlphaTransforms || derivations.Count is not 0) && (alphaCrop != crop || alphaOrientation != orientation))
                throw binding.Unsupported($"The alpha plane of the {binding.Name} image is not transformed as the color image.", "alpha plane with other transformations");
        }

        // The colors of the primary item are premultiplied by the alpha plane that it refers to, which is its own
        foreach (var reference in meta.References)
        {
            if (reference.Type is HeifFormat.Prem && !binding.Supports(HeifContainerFeatures.PremultipliedAlpha) && (reference.FromItemId == primaryId || reference.ToItemIds.AsSpan().Contains(primaryId)))
                throw binding.Unsupported($"The {binding.Name} image has premultiplied alpha.", "premultiplied alpha");

            if (reference.Type is not HeifFormat.Prem || reference.FromItemId != primaryId)
                continue;

            if (alphaItem is null || !reference.ToItemIds.AsSpan().Contains(alphaItem.Id))
                throw binding.Invalid("the image is premultiplied by an item that is not its alpha plane.");

            plan.IsPremultiplied = true;
        }

        // The properties that describe the image are those of the primary item, then those of the image it is derived from
        plan.ReadDescriptions(meta, payload, primary);
        foreach (var derivation in derivations)
        {
            if (!ReferenceEquals(derivation.Item, primary))
                plan.ReadDescriptions(meta, payload, derivation.Item);
        }

        if (!ReferenceEquals(plan.Color.Item, primary))
            plan.ReadDescriptions(meta, payload, plan.Color.Item);

        limits.EnsureCanvasWithinLimits(plan.Size.Width, plan.Size.Height);
        plan.ReadMetadataItems(meta, primaryId);
        return plan;
    }

    // An image that is built from other images: the transformations of the primary item apply to the image that is
    // built, like those of a coded image (the clean aperture selects a part of it, the rotation and the mirroring are
    // its orientation); the transformations of the other items are applied to the pixels they concern
    private void ReadTree(HeifMetaBox meta, ReadOnlySpan<byte> payload, HeifItem primary, ImageResourceLimits limits, CancellationToken cancellationToken)
    {
        var binding = _binding;
        var root = HeifImageNode.Create(binding, meta, payload, primary, limits, cancellationToken);
        Root = root;
        ReadTransforms(binding, payload, root.Image, [], out var crop, out var orientation);
        Crop = crop;
        Size = new Size(crop.Width, crop.Height);
        Orientation = orientation.ToExifOrientation();
        limits.EnsureCanvasWithinLimits(Size.Width, Size.Height);

        // The coded images: the first one stands for the image where a coded image is expected
        var coded = new List<HeifImageNode>();
        root.ForEachCoded(coded.Add);
        Color = coded[0].Image;
        foreach (var node in coded)
        {
            RootBitDepth = Math.Max(RootBitDepth, Math.Max(node.Image.BitDepth, node.Alpha?.BitDepth ?? 0));
        }

        // The colors of the image are described by the primary item, or else by the first image of the tree that is
        // described. Nothing converts the colors of an input image: every description of the tree must be that one (an
        // image without description is one of the image it is a part of)
        ReadDescriptions(meta, payload, primary);
        var nodes = new List<HeifImageNode>();
        root.ForEach(nodes.Add);
        foreach (var node in nodes)
        {
            if (Nclx is null && node.Nclx is { } first)
                Nclx = first;

            if (IccProfile.Length is 0)
                IccProfile = node.IccProfile;

            if (node.Nclx is { } description && Nclx is { } declared && (description.ColorPrimaries != declared.ColorPrimaries || description.TransferCharacteristics != declared.TransferCharacteristics))
                throw binding.Unsupported($"The images that the {binding.Name} image is built from do not have the same color primaries and transfer characteristics.", "derived image of several color spaces");

            if (node.IccProfile.Length is not 0 && !payload.Slice(node.IccProfile.Offset, node.IccProfile.Length).SequenceEqual(payload.Slice(IccProfile.Offset, IccProfile.Length)))
                throw binding.Unsupported($"The images that the {binding.Name} image is built from do not have the same ICC profile.", "derived image of several color spaces");
        }

        // The pixels of the image are red, green and blue samples in full range, whatever its coded images are
        if (Nclx is { } nclx)
            Nclx = new CicpColorDescription(nclx.ColorPrimaries, nclx.TransferCharacteristics, 0, fullRange: true);

        ReadMetadataItems(meta, primary.Id);
    }

    private void ReadMetadataItems(HeifMetaBox meta, uint primaryId)
    {
        foreach (var reference in meta.References)
        {
            if (reference.Type is not HeifFormat.Cdsc || !reference.ToItemIds.AsSpan().Contains(primaryId) || !meta.Items.TryGetValue(reference.FromItemId, out var item))
                continue;

            if (item.Type is HeifFormat.Exif)
            {
                Exif ??= item;
            }
            else if (item.IsXmp)
            {
                Xmp ??= item;
            }
        }
    }

    private static HeifCodedImage ResolveImage(HeifCodecBinding binding, HeifMetaBox meta, ReadOnlySpan<byte> payload, HeifItem item, ImageResourceLimits limits, List<HeifCodedImage> derivations)
    {
        while (item.Type is HeifFormat.Iden && binding.Supports(HeifContainerFeatures.DerivedImages))
        {
            foreach (var derivation in derivations)
            {
                if (ReferenceEquals(derivation.Item, item))
                    throw binding.Invalid("a derived image is derived from itself.");
            }

            if (derivations.Count == MaxDerivationDepth)
                throw binding.Unsupported($"The {binding.Name} image is derived through more than {MaxDerivationDepth} derivations.", "derivation depth");

            derivations.Add(HeifCodedImage.CreateIdentityDerivation(binding, meta, payload, item, limits));
            HeifItemReference? reference = null;
            foreach (var candidate in meta.References)
            {
                if (candidate.Type is HeifFormat.Dimg && candidate.FromItemId == item.Id)
                {
                    if (reference is not null)
                        throw binding.Invalid("a derived image has two lists of input images.");

                    reference = candidate;
                }
            }

            if (reference is null || reference.ToItemIds.Length is not 1)
                throw binding.Invalid("an identity derivation does not have one input image.");

            if (!meta.Items.TryGetValue(reference.ToItemIds[0], out var input) || input.Type is 0)
                throw binding.Invalid("the input image of a derived image does not exist.");

            item = input;
        }

        return HeifCodedImage.Create(binding, meta, payload, item, limits);
    }

    public static bool IsCodedWith(HeifCodecBinding binding, HeifMetaBox meta, uint? itemId = null)
    {
        if ((itemId ?? meta.PrimaryItemId) is not { } primaryId || !meta.Items.TryGetValue(primaryId, out var item))
            return false;

        for (var depth = 0; depth <= HeifImageNode.MaxDepth && item.Type is HeifFormat.Grid or HeifFormat.Iden or HeifFormat.Iovl; depth++)
        {
            if (item.Type is not HeifFormat.Grid && !binding.Supports(HeifContainerFeatures.DerivedImages))
                return false;

            HeifItem? input = null;
            foreach (var reference in meta.References)
            {
                if (reference.Type is HeifFormat.Dimg && reference.FromItemId == item.Id && reference.ToItemIds.Length > 0)
                {
                    meta.Items.TryGetValue(reference.ToItemIds[0], out input);
                    break;
                }
            }

            if (input is null)
                return false;

            item = input;
        }

        return binding.IsCodedItemType(item.Type);
    }

    internal static bool IsAlphaAuxiliary(HeifCodecBinding binding, HeifMetaBox meta, ReadOnlySpan<byte> payload, HeifItem item)
    {
        foreach (var (index, _) in item.Properties)
        {
            var (type, offset, length) = meta.Properties[index - 1];
            if (type is not HeifFormat.AuxC)
                continue;

            var reader = new HeifBoxReader(payload.Slice(offset, length), binding);
            reader.ReadFullBoxHeader();
            return binding.IsAlphaAuxiliaryType(reader.ReadCString());
        }

        return false;
    }

    // The transformative properties apply in the order of their association (ISO/IEC 23008-12, section 6.5): MIAF orders
    // them clap, irot, imir, and the files that do otherwise are read as they are written. Those of the coded image apply
    // first, then those of each identity derivation, from the one that has the coded image for input to the item that is
    // presented. The pixels stay as they are coded: what is computed is the part of the coded image that is presented,
    // and the orientation that presents it
    private static void ReadTransforms(HeifCodecBinding binding, ReadOnlySpan<byte> payload, HeifCodedImage coded, List<HeifCodedImage> derivations, out Rectangle crop, out OrientationTransform orientation)
    {
        crop = new Rectangle(0, 0, coded.Size.Width, coded.Size.Height);
        orientation = OrientationTransform.Identity;
        for (var i = derivations.Count; i >= 0; i--)
        {
            var image = i == derivations.Count ? coded : derivations[i];
            // The size of a derived image is the size of its input, as the input is presented
            if (i < derivations.Count && image.Size != orientation.GetOutputSize(new Size(crop.Width, crop.Height)))
                throw binding.Invalid("the size of an identity derivation is not the size of its input image.");

            foreach (var (type, offset, length) in image.Transforms)
            {
                var reader = new HeifBoxReader(payload.Slice(offset, length), binding);
                switch (type)
                {
                    case HeifFormat.Clap:
                    {
                        // The aperture is a part of the image as the transformations before it present it. The pixels stay
                        // as they are coded: the aperture selects the samples that it shows, and the orientation is unchanged
                        var presented = orientation.GetOutputSize(new Size(crop.Width, crop.Height));
                        var aperture = orientation.MapRectangleToSource(new Size(crop.Width, crop.Height), HeifCleanAperture.Read(ref reader, presented));
                        crop = new Rectangle(crop.X + aperture.X, crop.Y + aperture.Y, aperture.Width, aperture.Height);
                        break;
                    }

                    case HeifFormat.Irot:
                        // Anti-clockwise, by multiples of 90 degrees
                        orientation = orientation.Then((reader.ReadByte() & 3) switch
                        {
                            1 => OrientationTransform.ForRotation(RotateMode.Rotate270),
                            2 => OrientationTransform.ForRotation(RotateMode.Rotate180),
                            3 => OrientationTransform.ForRotation(RotateMode.Rotate90),
                            _ => OrientationTransform.Identity,
                        });
                        break;
                    default:
                        // imir: 0 exchanges the top and the bottom of the image, 1 its left and its right
                        orientation = orientation.Then(OrientationTransform.ForFlip((reader.ReadByte() & 1) is 0 ? FlipMode.Vertical : FlipMode.Horizontal));
                        break;
                }
            }
        }
    }

    // The properties that describe an image without changing its samples: the first one of each type, on the first item
    // that has one
    private void ReadDescriptions(HeifMetaBox meta, ReadOnlySpan<byte> payload, HeifItem item)
    {
        var binding = _binding;
        foreach (var (index, _) in item.Properties)
        {
            var (type, offset, length) = meta.Properties[index - 1];
            var reader = new HeifBoxReader(payload.Slice(offset, length), binding);
            switch (type)
            {
                case HeifFormat.Colr:
                    ReadColorInformation(ref reader, offset);
                    break;
                case HeifFormat.Pasp:
                    var pixelAspectRatio = HeifPresentationBoxes.ReadPixelAspectRatio(ref reader);
                    if (binding.Supports(HeifContainerFeatures.DisplayMetadata))
                        PixelAspectRatio ??= pixelAspectRatio;

                    break;
                case HeifFormat.Clli when binding.Supports(HeifContainerFeatures.DisplayMetadata):
                    ContentLightLevel ??= HeifPresentationBoxes.ReadContentLightLevel(ref reader);
                    break;
                case HeifFormat.Mdcv when binding.Supports(HeifContainerFeatures.DisplayMetadata):
                    MasteringDisplay ??= HeifPresentationBoxes.ReadMasteringDisplay(ref reader);
                    break;
                default:
                    break;
            }
        }
    }

    private void ReadColorInformation(ref HeifBoxReader reader, int offset)
    {
        var binding = _binding;
        var colorType = reader.ReadUInt32();
        if (colorType is HeifFormat.Nclx)
        {
            if (Nclx is not null)
                return;

            var primaries = reader.ReadUInt16();
            var transfer = reader.ReadUInt16();
            var matrix = reader.ReadUInt16();
            var fullRange = (reader.ReadByte() & 0x80) is not 0;
            if (primaries > 255 || transfer > 255 || matrix > 255)
                throw binding.Invalid("a color description code point is out of range.");

            Nclx = new CicpColorDescription((byte)primaries, (byte)transfer, (byte)matrix, fullRange);
        }
        else if (colorType is HeifFormat.Prof or HeifFormat.RICC && IccProfile.Length is 0)
        {
            IccProfile = (offset + reader.Position, reader.Remaining);
        }
    }
}
