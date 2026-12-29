using ChurchPresenter.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ChurchPresenter.Storage;

/// <summary>What a document is. The numbers are stored, so they never change; add new kinds at the end.</summary>
public enum ContentKind
{
    Presentation = 1, Playlist = 2, Theme = 3, Prop = 4, StageLayout = 5, LayerSet = 6, Look = 7, ClearGroup = 8,
    Timer = 9, Message = 10, AudioPlaylist = 11, Macro = 12, Group = 13, Label = 14, Shader = 15, Mask = 16, Input = 17, AudioInput = 18, Capture = 19,
    /// <summary>A media cue. It has its own table; the kind marks references to it.</summary>
    MediaCue = 20, Style = 21,
}

/// <summary>What a folder holds. Stored as a number.</summary>
public enum FolderKind { Presentations = 1, Media = 2, Audio = 3 }

/// <summary>A folder of the library: "Hymns", or the bin "Backgrounds".</summary>
public sealed class StoredFolder
{
    public Guid Id { get; set; }
    public FolderKind Kind { get; set; }
    public string Name { get; set; } = "";
    public int Order { get; set; }
}

/// <summary>
/// One content item: a presentation, playlist, prop, theme, stage layout and so on. The columns hold what the app lists,
/// finds and links; Json holds the content, which one editor reads and writes as a whole.
/// </summary>
public sealed class StoredDocument
{
    public Guid Id { get; set; }
    public ContentKind Kind { get; set; }
    public string Name { get; set; } = "";
    public Guid? FolderId { get; set; }
    /// <summary>False for a presentation that only services use, such as a passage added from search. It goes when no service uses it.</summary>
    public bool InLibrary { get; set; } = true;
    public int Order { get; set; }
    public string Json { get; set; } = "";
    /// <summary>What a list shows without the content, as JSON.</summary>
    public string Summary { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime ModifiedAt { get; set; }
    /// <summary>When it was deleted; null while it is in the library.</summary>
    public DateTime? DeletedAt { get; set; }
    public List<StoredReference> References { get; set; } = [];
}

/// <summary>
/// One document uses another document or a media cue. Written in the same transaction as the document's content. There is
/// no foreign key on the target: a reference to an item that is gone stays, so the app can say what is missing.
/// </summary>
public sealed class StoredReference
{
    public Guid DocumentId { get; set; }
    public Guid TargetId { get; set; }
    public ContentKind TargetKind { get; set; }
}

/// <summary>
/// What a video or a song does when it is over. The numbers are in the library: 0 and 1 are from the time when an item only had a
/// loop or none. Hold leaves the last picture on the screens, Stop clears the layer, and Next goes to what comes after it.
/// </summary>
public enum EndAction { Hold = 0, Loop = 1, Stop = 2, Next = 3 }

/// <summary>
/// An item of the media or audio bin: how to play a file. Two cues can play one file in two ways, for example a loop and
/// the same video from 0:10 to 0:20.
/// </summary>
public sealed class StoredCue
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>False for the media bin, true for the audio bin.</summary>
    public bool IsAudio { get; set; }
    public Guid? FolderId { get; set; }
    /// <summary>The file it plays; null for a live input, or when the file was never found.</summary>
    public Guid? FileId { get; set; }
    public StoredFile? File { get; set; }
    /// <summary>The live input it shows, such as "NDI · Camera 1"; empty for a file.</summary>
    public string Input { get; set; } = "";
    /// <summary>The artist or another line under the name.</summary>
    public string Detail { get; set; } = "";
    public EndAction AtEnd { get; set; }
    /// <summary>True when it takes the words off the screens as it comes on; false when it plays under them.</summary>
    public bool Foreground { get; set; }
    public double StartSeconds { get; set; }
    /// <summary>Where it stops; 0 for the end of the file.</summary>
    public double EndSeconds { get; set; }
    public double Volume { get; set; } = 1;
    /// <summary>How the picture fills the screen: Fill, Fit or Stretch.</summary>
    public string Scale { get; set; } = "Fill";
    /// <summary>How fast a video plays: 0.5 is half as fast as the file.</summary>
    public double Speed { get; set; } = 1;
    public Flip Flip { get; set; }
    /// <summary>The transition that brings it, as JSON; empty for the one of all media.</summary>
    public string Transition { get; set; } = "";
    /// <summary>The filters on its picture, as JSON; empty for none.</summary>
    public string Filters { get; set; } = "";
    public int Order { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ModifiedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public enum MediaType { Video = 1, Image = 2, Audio = 3 }

/// <summary>One file the library owns, found by its content.</summary>
public sealed class StoredFile
{
    public Guid Id { get; set; }
    public string Sha256 { get; set; } = "";
    public long Bytes { get; set; }
    public MediaType Type { get; set; }
    /// <summary>The name the file had when it was imported.</summary>
    public string OriginalName { get; set; } = "";
    public string Extension { get; set; } = "";
    /// <summary>Relative to the library folder.</summary>
    public string Path { get; set; } = "";
    public double Seconds { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime AddedAt { get; set; }
    public List<StoredCue> Cues { get; set; } = [];
}

/// <summary>A setting of this library, as JSON under a fixed key.</summary>
public sealed class StoredSetting
{
    public string Key { get; set; } = "";
    public string Json { get; set; } = "";
}

/// <summary>The library database. Use it through <see cref="LibraryStore"/>, which gives each unit of work a new context.</summary>
public sealed class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
{
    public DbSet<StoredFolder> Folders => Set<StoredFolder>();
    public DbSet<StoredDocument> Documents => Set<StoredDocument>();
    public DbSet<StoredReference> References => Set<StoredReference>();
    public DbSet<StoredCue> Cues => Set<StoredCue>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<StoredSetting> Settings => Set<StoredSetting>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c) =>
        // SQLite has no date type and cannot sort one that is text with an offset, so times are UTC ticks.
        c.Properties<DateTime>().HaveConversion<UtcTicks>();

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<StoredFolder>().HasIndex(f => f.Kind);
        m.Entity<StoredDocument>(d =>
        {
            d.HasIndex(x => x.Kind);
            d.HasOne<StoredFolder>().WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.SetNull);
            d.HasMany(x => x.References).WithOne().HasForeignKey(r => r.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<StoredReference>(r =>
        {
            r.HasKey(x => new { x.DocumentId, x.TargetId });
            r.HasIndex(x => x.TargetId);
        });
        m.Entity<StoredCue>(c =>
        {
            c.HasOne<StoredFolder>().WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.SetNull);
            // Restrict: a file row goes only after every cue that plays it, so the database itself stops a wrong cleanup.
            c.HasOne(x => x.File).WithMany(f => f.Cues).HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<StoredFile>(f =>
        {
            f.HasIndex(x => x.Sha256).IsUnique();
            f.Property(x => x.Path).UseCollation("NOCASE");
            f.HasIndex(x => x.Path).IsUnique();
        });
        m.Entity<StoredSetting>().HasKey(s => s.Key);
        foreach (var e in m.Model.GetEntityTypes())
            foreach (var p in e.GetProperties().Where(p => p.ClrType == typeof(Guid) && p.IsPrimaryKey())) p.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }

    sealed class UtcTicks() : ValueConverter<DateTime, long>(d => d.ToUniversalTime().Ticks, t => new DateTime(t, DateTimeKind.Utc));
}

/// <summary>Gives "dotnet ef" a context. The app never uses it.</summary>
public sealed class DesignTimeLibrary : IDesignTimeDbContextFactory<LibraryContext>
{
    public LibraryContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LibraryContext>().UseSqlite("Data Source=design.db").Options);
}
