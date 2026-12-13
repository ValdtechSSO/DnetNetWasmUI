// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcProfileTierLevel
{
    private HevcProfileTierLevel()
    {
    }

    public int GeneralProfileSpace { get; private init; }

    public bool GeneralTierFlag { get; private init; }

    public int GeneralProfileIdc { get; private init; }

    public uint GeneralProfileCompatibilityFlags { get; private init; }

    public ulong GeneralConstraintIndicatorFlags { get; private init; }

    public int GeneralLevelIdc { get; private init; }

    public bool GeneralProgressiveSourceFlag => (GeneralConstraintIndicatorFlags & (1UL << 47)) is not 0;

    public bool GeneralInterlacedSourceFlag => (GeneralConstraintIndicatorFlags & (1UL << 46)) is not 0;

    public static HevcProfileTierLevel Parse(ref HevcBitReader reader, bool profilePresentFlag, int maxNumSubLayersMinus1)
    {
        var profileSpace = 0;
        var tierFlag = false;
        var profileIdc = 0;
        uint compatibilityFlags = 0;
        ulong constraintFlags = 0;
        if (profilePresentFlag)
        {
            profileSpace = (int)reader.ReadBits(2);
            tierFlag = reader.ReadFlag();
            profileIdc = (int)reader.ReadBits(5);
            compatibilityFlags = reader.ReadBits(32);

            // The number of bits of the constraint flags does not depend on the profile: 4 source flags, 43 flags that the
            // profiles define or reserve, and general_inbld_flag or a reserved bit
            constraintFlags = ((ulong)reader.ReadBits(16) << 32) | reader.ReadBits(32);

            // Clause 7.4.4: a decoder ignores the coded video sequences of another profile space
            if (profileSpace is not 0)
                throw HevcErrors.Unsupported("profile space " + profileSpace.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var levelIdc = (int)reader.ReadBits(8);
        Span<bool> subLayerProfilePresentFlag = stackalloc bool[8];
        Span<bool> subLayerLevelPresentFlag = stackalloc bool[8];
        for (var i = 0; i < maxNumSubLayersMinus1; i++)
        {
            subLayerProfilePresentFlag[i] = reader.ReadFlag();
            subLayerLevelPresentFlag[i] = reader.ReadFlag();
        }

        if (maxNumSubLayersMinus1 > 0)
        {
            // reserved_zero_2bits[ i ]
            reader.Skip(2 * (8 - maxNumSubLayersMinus1));
        }

        for (var i = 0; i < maxNumSubLayersMinus1; i++)
        {
            if (subLayerProfilePresentFlag[i])
            {
                reader.Skip(88);
            }

            if (subLayerLevelPresentFlag[i])
            {
                reader.Skip(8);
            }
        }

        return new HevcProfileTierLevel
        {
            GeneralProfileSpace = profileSpace,
            GeneralTierFlag = tierFlag,
            GeneralProfileIdc = profileIdc,
            GeneralProfileCompatibilityFlags = compatibilityFlags,
            GeneralConstraintIndicatorFlags = constraintFlags,
            GeneralLevelIdc = levelIdc,
        };
    }
}
