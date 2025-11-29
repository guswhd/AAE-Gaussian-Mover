using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Barracuda;

public class ONNXModelLoader : MonoBehaviour
{
    public NNModel modelAsset;
    private Model runtimeModel;
    private IWorker worker;

    public void Initialize()
    {
        // Load the model
        runtimeModel = ModelLoader.Load(modelAsset);
        worker = WorkerFactory.CreateWorker(WorkerFactory.Type.ComputePrecompiled, runtimeModel);
    }

    public float[] RunModel(float[] inputArray, int numPoints, int numDimensions)
    {
        // Create input tensor
        Tensor inputTensor = new Tensor(new int[] { 1, numPoints, numDimensions }, inputArray);

        // Execute the model
        worker.Execute(inputTensor);

        // Get output tensor
        Tensor outputTensor = worker.PeekOutput();

        // Process the output
        float[] outputArray = outputTensor.ToReadOnlyArray();

        // Dispose of tensors
        inputTensor.Dispose();
        outputTensor.Dispose();

        return outputArray; // 결과 반환
    }

    private void OnDestroy()
    {
        worker?.Dispose();
    }
}
