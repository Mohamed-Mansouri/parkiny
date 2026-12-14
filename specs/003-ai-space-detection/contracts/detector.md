# Contract: ISpaceDetector (M1, server side)

The one seam between the builder and the detection technique (research.md R2). The endpoints, storage,
geometry and UI depend only on this interface, so D1 changes only which implementation is registered.

```csharp
public interface ISpaceDetector
{
    /// True when this detector sends the image to a service outside Parkiny (FR-023 notice).
    bool SendsImageOutside { get; }

    /// False when nothing is configured: the endpoint answers detection_unavailable without calling it.
    bool IsAvailable { get; }

    /// Rotated rectangles in pixels of the given image (after EXIF orientation).
    /// Throws DetectionUnavailableException when the service can't be used or its answer can't be read;
    /// honours the token (the endpoint's 55 s limit and the client's cancel).
    Task<IReadOnlyList<PixelRect>> DetectAsync(DetectionImage image, CancellationToken cancellationToken);
}

public sealed record DetectionImage(ReadOnlyMemory<byte> Bytes, string ContentType, int PixelWidth, int PixelHeight);

public sealed record PixelRect(double X, double Y, double Width, double Length, double Rotation);
```

Signatures are indicative; tasks set the exact code.

## Implementations

| Class | When | `SendsImageOutside` |
|---|---|---|
| `UnavailableSpaceDetector` | Default: nothing configured. `IsAvailable = false` | false |
| `OnnxSpaceDetector` | D1 = A | false |
| `VisionSpaceDetector` | D1 = B | true |
| `RowVisionSpaceDetector` | D1 = C: calls the vision model for rows, then `RowExpansion` (shared, data-model.md "Row") | true |
| Test fake | Test host only: returns a scripted list, waits, throws, or honours cancellation. **Never registered by the app** | configurable |

Configuration (`Detection` section; secrets in user secrets or environment variables only):
- `Provider`: `None` (default), `Onnx`, `Vision` or `RowVision`;
- `TimeoutSeconds`: 55;
- the provider endpoint and model name;
- the key.

## Prompt and JSON shape (B and C)

Both send the image (resized to at most ~1500 px on its long side, to reduce tokens) with
instructions, and ask for JSON only, matching a schema. Coordinates are in pixels of the image as sent.
The server scales them back to the stored image.

**B, spaces**:
```json
{ "spaces": [ { "cx": 0, "cy": 0, "width": 0, "length": 0, "angle": 0 } ] }
```
The instructions say:
- every marked parking space counts, **including those under a car**;
- no aisles, entrances or zones (FR-019);
- `angle` is the long side's direction in degrees.

**C, rows**:
```json
{ "rows": [ { "x1": 0, "y1": 0, "x2": 0, "y2": 0, "depth": 0, "count": 0, "angle": 90, "side": "left" } ] }
```
The instructions say:
- a row is a straight run of same-size spaces side by side;
- (x1, y1)–(x2, y2) is the row's front edge along the aisle;
- `depth` is how far the spaces reach from that edge;
- `count` includes spaces under cars;
- `angle` is one of 90, 60, 45 or 0;
- `side` says which side of the edge the spaces lie on.

**Reading the answer**: invalid JSON, a missing field, or numbers out of range lead to
`DetectionUnavailableException` (the "unavailable" message), never to a partial guess. An empty list is
a valid "none found".

## Option A notes

- Input: the image letterboxed to the model's size (e.g. 1024 px).
- Output: OBB rows, decoded, then confidence ≥ threshold (set in the spike), then rotated NMS, then
  mapped back to image pixels.
- The model file lives outside the repo or in Git LFS (decided in tasks if A is chosen). Its licence
  is recorded in research.md.
