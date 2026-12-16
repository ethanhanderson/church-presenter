namespace ChurchPresenter.Models.Settings;

/// <summary>
/// Where a persisted settings record belongs (REQ-ADM-001). See I66.
/// </summary>
public enum PortabilityClass
{
    /// <summary>Show behavior that travels with the content root and in <c>.cpsupport</c> (Looks, screens, timers, macros).</summary>
    PortableShow,

    /// <summary>Per-user UI preferences (theme, editor density, window layout, language). Never in a package.</summary>
    UserUi,

    /// <summary>Bindings to this PC (display ids, devices, content root, bind addresses, secrets). Under MachineState only.</summary>
    MachineBinding,

    /// <summary>Derived data (thumbnails, indexes, prepared cues). Never a source of truth; never in a package.</summary>
    Cache,
}

/// <summary>
/// Declares the <see cref="PortabilityClass"/> of one persisted settings file record. Every top-level settings record
/// carries exactly one (I66). The value is the TARGET class; where storage differs, a caveat names it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class PortabilityAttribute(PortabilityClass value) : Attribute
{
    /// <summary>The declared class.</summary>
    public PortabilityClass Value { get; } = value;
}
