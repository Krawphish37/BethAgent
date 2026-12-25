// The merged Data folder (DataView.cs) as the file system Mutagen is given: a path under the Data folder is the file the merge
// shows there, the game's ini and plugins.txt are the profile's where it has its own, and every other path is itself. Mutagen
// reads through it which archives go with a plugin, the strings files of a localized plugin and the masters' headers; it asks
// for a folder's files, whether a file is there, its size and date, and its bytes. Nothing is ever written through it.
using System.IO.Abstractions;

namespace BethAgent.Index;

sealed class MergedFileSystem : FileSystem
{
    public MergedFileSystem(MergedData data)
    {
        File = new Files_(this, data); Directory = new Folders_(this, data);
        FileInfo = new Infos(this, base.FileInfo, data); FileStream = new Streams(this, base.FileStream, data);
    }

    public override IFile File { get; }
    public override IDirectory Directory { get; }
    public override IFileInfoFactory FileInfo { get; }
    public override IFileStreamFactory FileStream { get; }

    sealed class Files_ : FileWrapper
    {
        readonly MergedData _d;
        public Files_(IFileSystem fs, MergedData d) : base(fs) { _d = d; }
        public override bool Exists(string? path) => path != null && base.Exists(_d.Real(path));
        public override DateTime GetLastWriteTime(string path) => base.GetLastWriteTime(_d.Real(path));
        public override DateTime GetLastWriteTimeUtc(string path) => base.GetLastWriteTimeUtc(_d.Real(path));
        public override FileAttributes GetAttributes(string path) => base.GetAttributes(_d.Real(path));
        public override FileSystemStream Open(string path, FileMode mode) => base.Open(_d.Real(path), mode);
        public override FileSystemStream Open(string path, FileMode mode, FileAccess access) => base.Open(_d.Real(path), mode, access);
        public override FileSystemStream Open(string path, FileMode mode, FileAccess access, FileShare share) => base.Open(_d.Real(path), mode, access, share);
        public override FileSystemStream Open(string path, FileStreamOptions options) => base.Open(_d.Real(path), options);
        public override FileSystemStream OpenRead(string path) => base.OpenRead(_d.Real(path));
        public override StreamReader OpenText(string path) => base.OpenText(_d.Real(path));
        public override byte[] ReadAllBytes(string path) => base.ReadAllBytes(_d.Real(path));
        public override string[] ReadAllLines(string path) => base.ReadAllLines(_d.Real(path));
        public override string[] ReadAllLines(string path, System.Text.Encoding encoding) => base.ReadAllLines(_d.Real(path), encoding);
        public override string ReadAllText(string path) => base.ReadAllText(_d.Real(path));
        public override string ReadAllText(string path, System.Text.Encoding encoding) => base.ReadAllText(_d.Real(path), encoding);
        public override IEnumerable<string> ReadLines(string path) => base.ReadLines(_d.Real(path));
        public override IEnumerable<string> ReadLines(string path, System.Text.Encoding encoding) => base.ReadLines(_d.Real(path), encoding);
    }

    /// <summary>The files of a folder of Data are named by their place in Data: what is asked of one of them next comes through here again.</summary>
    sealed class Folders_ : DirectoryWrapper
    {
        readonly MergedData _d;
        public Folders_(IFileSystem fs, MergedData d) : base(fs) { _d = d; }

        public override bool Exists(string? path) => path != null && (_d.Relative(path) is { } rel ? _d.HasFolder(rel) : base.Exists(path));

        IEnumerable<string>? Merged(string path, string pattern) =>
            _d.Relative(path) is { } rel ? _d.Entries(rel, pattern).Select(e => System.IO.Path.Combine(path, e.Name)) : null;

        public override IEnumerable<string> EnumerateFiles(string path) => Merged(path, "*") ?? base.EnumerateFiles(path);
        public override IEnumerable<string> EnumerateFiles(string path, string searchPattern) => Merged(path, searchPattern) ?? base.EnumerateFiles(path, searchPattern);
        public override IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption) =>
            searchOption == SearchOption.TopDirectoryOnly && Merged(path, searchPattern) is { } m ? m : Below(path, searchPattern) ?? base.EnumerateFiles(path, searchPattern, searchOption);
        public override IEnumerable<string> EnumerateFiles(string path, string searchPattern, EnumerationOptions enumerationOptions) =>
            !enumerationOptions.RecurseSubdirectories && Merged(path, searchPattern) is { } m ? m : Below(path, searchPattern) ?? base.EnumerateFiles(path, searchPattern, enumerationOptions);
        public override string[] GetFiles(string path) => EnumerateFiles(path).ToArray();
        public override string[] GetFiles(string path, string searchPattern) => EnumerateFiles(path, searchPattern).ToArray();
        public override string[] GetFiles(string path, string searchPattern, SearchOption searchOption) => EnumerateFiles(path, searchPattern, searchOption).ToArray();
        public override string[] GetFiles(string path, string searchPattern, EnumerationOptions enumerationOptions) => EnumerateFiles(path, searchPattern, enumerationOptions).ToArray();

        /// <summary>With the folders below: Mutagen doesn't ask for that today.</summary>
        IEnumerable<string>? Below(string path, string pattern) => _d.Relative(path) == null ? null
            : throw new NotSupportedException($"the files of {path} with those of the folders below it aren't given through the merged Data folder");
    }

    sealed class Infos : IFileInfoFactory
    {
        readonly IFileInfoFactory _of; readonly MergedData _d;
        public Infos(IFileSystem fs, IFileInfoFactory of, MergedData d) { FileSystem = fs; _of = of; _d = d; }
        public IFileSystem FileSystem { get; }
        public IFileInfo New(string fileName) => _of.New(_d.Real(fileName));
        public IFileInfo? Wrap(FileInfo? fileInfo) => _of.Wrap(fileInfo);
    }

    sealed class Streams : IFileStreamFactory
    {
        readonly IFileStreamFactory _of; readonly MergedData _d;
        public Streams(IFileSystem fs, IFileStreamFactory of, MergedData d) { FileSystem = fs; _of = of; _d = d; }
        public IFileSystem FileSystem { get; }
        public FileSystemStream New(Microsoft.Win32.SafeHandles.SafeFileHandle handle, FileAccess access) => _of.New(handle, access);
        public FileSystemStream New(Microsoft.Win32.SafeHandles.SafeFileHandle handle, FileAccess access, int bufferSize) => _of.New(handle, access, bufferSize);
        public FileSystemStream New(Microsoft.Win32.SafeHandles.SafeFileHandle handle, FileAccess access, int bufferSize, bool isAsync) => _of.New(handle, access, bufferSize, isAsync);
        public FileSystemStream New(string path, FileMode mode) => _of.New(_d.Real(path), mode);
        public FileSystemStream New(string path, FileMode mode, FileAccess access) => _of.New(_d.Real(path), mode, access);
        public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share) => _of.New(_d.Real(path), mode, access, share);
        public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize) => _of.New(_d.Real(path), mode, access, share, bufferSize);
        public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, bool useAsync) => _of.New(_d.Real(path), mode, access, share, bufferSize, useAsync);
        public FileSystemStream New(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, FileOptions options) => _of.New(_d.Real(path), mode, access, share, bufferSize, options);
        public FileSystemStream New(string path, FileStreamOptions options) => _of.New(_d.Real(path), options);
        public FileSystemStream Wrap(FileStream fileStream) => _of.Wrap(fileStream);
    }
}
