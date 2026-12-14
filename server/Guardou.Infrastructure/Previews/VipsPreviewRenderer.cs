using Guardou.Application.Files;
using Guardou.Application.Previews;
using Guardou.Domain.Files;
using Guardou.Domain.Previews;
using Guardou.Infrastructure.Files;
using Guardou.Infrastructure.Storage;
using NetVips;

namespace Guardou.Infrastructure.Previews;

internal sealed class VipsPreviewRenderer(IEnumerable<IImageSource> sources, LocalBlobStore blobs, StoragePaths paths) : IPreviewRenderer
{
    private const int Quality = 80;
    private const string OrientationField = "orientation";
    private const string SourceName = "source";

    private readonly IImageSource[] _sources = sources.ToArray();

    static VipsPreviewRenderer()
    {
        VipsDefaults.Apply();
    }

    public bool Supports(string fileName)
    {
        return SourceFor(fileName) is not null;
    }

    public async Task<IReadOnlyDictionary<PreviewSize, byte[]>> RenderAsync(
        StoredBlob blob,
        string fileName,
        CancellationToken cancellationToken)
    {
        IImageSource source = SourceFor(fileName) ?? throw new InvalidDataException($"The file '{fileName}' has no preview.");
        if (blob.Encryption is null)
        {
            return await RenderAsync(source, blobs.PathOf(blob.Key), cancellationToken);
        }

        using ScratchDirectory scratch = new(paths.TemporaryDirectory);
        string path = scratch.Combine($"{SourceName}.{ItemName.Extension(fileName)}");
        await using (Stream content = blobs.OpenRead(blob))
        {
            await using FileStream target = File.Create(path);
            await content.CopyToAsync(target, cancellationToken);
        }

        return await RenderAsync(source, path, cancellationToken);
    }

    private static async Task<IReadOnlyDictionary<PreviewSize, byte[]>> RenderAsync(
        IImageSource source,
        string path,
        CancellationToken cancellationToken)
    {
        using ISourceImage image = await source.ReadAsync(path, cancellationToken);
        return PreviewSizes.All.ToDictionary(size => size, size => Encode(image, size));
    }

    private IImageSource? SourceFor(string fileName)
    {
        string extension = ItemName.Extension(fileName);
        return _sources.FirstOrDefault(source => source.Supports(extension));
    }

    private static byte[] Encode(ISourceImage image, PreviewSize size)
    {
        int edge = PreviewSizes.MaximumEdge(size);
        using Image thumbnail = image.Thumbnail(edge);
        using Image oriented = Orient(thumbnail, image.Orientation);
        return oriented.WebpsaveBuffer(q: Quality, keep: Enums.ForeignKeep.None);
    }

    private static Image Orient(Image image, int orientation)
    {
        if (orientation == TiffOrientation.Normal)
        {
            return image.Copy();
        }

        using Image tagged = image.Mutate(mutable => mutable.Set(GValue.GIntType, OrientationField, orientation));
        return tagged.Autorot();
    }
}
