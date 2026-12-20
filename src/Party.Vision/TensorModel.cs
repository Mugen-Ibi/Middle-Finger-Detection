using System.Reflection;
using Microsoft.ML.OnnxRuntime;

namespace Party.Vision;

/// <summary>Owns the ONNX session and a fixed set of input/output buffers for a single worker.</summary>
internal sealed class TensorModel : IDisposable
{
    private readonly InferenceSession session;
    private readonly RunOptions run = new();
    private readonly OrtValue[] inputs;
    private readonly OrtValue[] outputs;
    private readonly string[] outputNames;

    public TensorModel(string name, int side, params string[] outputNames)
    {
        using var options = new SessionOptions
        {
            InterOpNumThreads = 1,
            IntraOpNumThreads = 2,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
        };
        // A second CPU worker is useful during convolution, but must not busy-wait between frames.
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        using var model = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Party.Vision.Models.{name}.onnx")
            ?? throw new InvalidDataException("Model resource missing.");
        var bytes = new byte[model.Length];
        model.ReadExactly(bytes);
        session = new InferenceSession(bytes, options);
        Input = GC.AllocateArray<float>(side * side * 3, pinned: true);
        inputs = [OrtValue.CreateTensorValueFromMemory<float>(Input, [1, side, side, 3])];
        this.outputNames = outputNames;
        outputs = new OrtValue[outputNames.Length];
        for (int i = 0; i < outputs.Length; i++)
        {
            long[] shape = Array.ConvertAll(session.OutputMetadata[outputNames[i]].Dimensions, n => (long)n);
            outputs[i] = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance,
                Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Float, shape);
        }
    }

    public float[] Input { get; }
    public ReadOnlySpan<float> Output(int index) => outputs[index].GetTensorDataAsSpan<float>();

    public void Run() => session.Run(run, session.InputNames, inputs, outputNames, outputs);

    public void Dispose()
    {
        foreach (var tensor in inputs)
            tensor.Dispose();
        foreach (var tensor in outputs)
            tensor.Dispose();
        run.Dispose();
        session.Dispose();
    }
}
