using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unity.Barracuda;
using Microsoft.Azure.Kinect.Sensor;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Unity.Mathematics;
using System.Text;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using UnityEditor;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using System.Diagnostics;


public class GaussianUpdater : MonoBehaviour
{
    private string maskFilePath = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\Data\\indices.bin";
    private string cubeFilePath = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\cube-only_pos.bytes";
    public ONNXModelLoader modelLoader;  // ONNX 모델 로더

    private Device kinect;
    private Transformation transformation;
    private Vector3 rotationAngles;  // 회전 각도 (Euler angles)
    private int[] pixelRangeI;
    private int[] pixelRangeJ;
    private Vector3 xRange;
    private Vector3 yRange;
    private Vector3 zRange;
    private List<int> nonZeroIndices; // mask.bin 파일에서 0이 아닌 인덱스들

    private float[] floatData;
    private Vector3[] vertices;
    private int floatCount;
    private int verticesCount;

    private float nextUpdateTime = 0f; // 다음 업데이트 시간

    public GameObject pointPrefab; // Prefab for visualizing points
    public Transform pointParent; // Parent transform for visualizing points

    void Start()
    {
        try
        {
            // mask 파일에서 0이 아닌 인덱스를 로드
            LoadNonZeroIndices();


            // 픽셀 범위 설정
            rotationAngles = new Vector3(-90, 0, 0);

            // 픽셀 범위 설정
            pixelRangeI = new int[] { 157, 203, 167, 193 };
            pixelRangeJ = new int[] { 117, 150, 127, 146 };

            // x, y, z 범위 설정
            xRange = new Vector3(-40, 40);
            yRange = new Vector3(-40, 40);
            zRange = new Vector3(0.4f, 0.53f);

            InitKinect();

            // ONNX 모델 로더 초기화
            modelLoader = GetComponent<ONNXModelLoader>();
            if (modelLoader == null)
            {
                UnityEngine.Debug.LogError("ONNXModelLoader component not found! Make sure the ONNXModelLoader script is attached to the same GameObject.");
                return;
            }

            // Barracuda 초기화
            modelLoader.Initialize();

            // cube-only_pos.bytes 파일 초기화
            InitCubeFile();
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"Initialization failed: {ex.Message}");
        }
    }

    private void InitKinect()
    {
        kinect = Device.Open(0);
        kinect.StartCameras(new DeviceConfiguration
        {
            ColorFormat = ImageFormat.ColorBGRA32,
            ColorResolution = ColorResolution.R720p,
            DepthMode = DepthMode.NFOV_2x2Binned,
            SynchronizedImagesOnly = true,
            CameraFPS = FPS.FPS30
        });
        transformation = kinect.GetCalibration().CreateTransformation();
        UnityEngine.Debug.Log("Kinect initialized successfully.");
    }

    private void LoadNonZeroIndices()
    {
        nonZeroIndices = new List<int>();
        using (FileStream fs = new FileStream(maskFilePath, FileMode.Open, FileAccess.Read))
        {
            byte[] buffer = new byte[4];
            while (fs.Read(buffer, 0, 4) > 0)
            {
                int index = BitConverter.ToInt32(buffer, 0);
                if (index != 0)
                {
                    nonZeroIndices.Add(index);
                }
            }
        }
        UnityEngine.Debug.Log($"Loaded {nonZeroIndices.Count} non-zero indices from mask file.");
    }

    private void InitCubeFile()
    {
        using (FileStream fs = new FileStream(cubeFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            byte[] byteData = new byte[fs.Length];
            fs.Read(byteData, 0, byteData.Length);

            floatCount = byteData.Length / 4;
            verticesCount = floatCount / 3;
            floatData = new float[floatCount];
            vertices = new Vector3[verticesCount];

            for (int i = 0; i < floatCount; i++)
            {
                floatData[i] = BitConverter.ToSingle(byteData, i * 4);
            }

            for (int j = 0; j < verticesCount; j++)
            {
                vertices[j] = new Vector3(floatData[3 * j], floatData[3 * j + 1], floatData[3 * j + 2]);
            }
        }
        UnityEngine.Debug.Log("Cube file initialized successfully.");
    }

    void Update()
    {
        if (Time.time >= nextUpdateTime)
        {
            KinectLoop();
            nextUpdateTime = Time.time + 0.01f; // 다음 업데이트 시간을 설정 (0.5초 간격)
        }
    }

    private void KinectLoop()
    {
        Stopwatch stopwatch = new Stopwatch();
        try
        {
            using (Capture capture = kinect.GetCapture())
            {
                if (capture.Depth != null)
                {
                    // Depth 이미지를 XYZ 포인트 클라우드로 변환
                    stopwatch.Start();
                    Image xyzImage = transformation.DepthImageToPointCloud(capture.Depth);
                    Short3[] xyzArray = xyzImage.GetPixels<Short3>().ToArray();

                    Vector3[] points = new Vector3[xyzArray.Length];
                    for (int i = 0; i < xyzArray.Length; i++)
                    {
                        points[i] = new Vector3(xyzArray[i].X * 0.001f, -xyzArray[i].Y * 0.001f, xyzArray[i].Z * 0.001f);
                    }

                    // 픽셀 범위 필터링
                    points = FilterByPixelRange(points, xyzArray, pixelRangeI, pixelRangeJ, xyzImage.WidthPixels, xyzImage.HeightPixels);


                    // x, y, z 범위 필터링
                    points = FilterPoints(points, xRange, yRange, zRange);

                    // 포인트 정규화
                    points = NormalizePointCloud(points);
                    ApplyRotation(points, rotationAngles);
                    stopwatch.Stop();
                    


                    /*// 실행 시간을 로그에 출력
                    string pointPath = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\Data\\pointcloud.txt";
                    using (StreamWriter writer = new StreamWriter(pointPath, true)) // 파일이 존재하면 끝에 추가
                    {
                        writer.WriteLine(stopwatch.ElapsedMilliseconds);
                    }*/

                    // 모델에 포인트 클라우드 데이터를 넣어 실행
                    if (modelLoader != null)
                    {
                        // 시간 측정 시작
                        stopwatch.Start();
                        float[] inputArray = ConvertToFloatArray(points);
                        float[] outputData = modelLoader.RunModel(inputArray, points.Length, 3);

                        // 결과를 cube-only_pos.bytes 파일에 업데이트
                        /*VisualizePoints(outputData, outputData.Length, 3); // Visualize points*/
                        UpdateVertices(outputData);
                        stopwatch.Stop();
                        /*VisualizePoints(outputData, outputData.Length, 3); // Visualize points*/


                        /*// 실행 시간을 로그에 출력
                        string logPath = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\Data\\rendering.txt";
                        using (StreamWriter writer = new StreamWriter(logPath, true)) // 파일이 존재하면 끝에 추가
                        {
                            writer.WriteLine(stopwatch.ElapsedMilliseconds);
                        }*/

                    }
                    else
                    {
                        UnityEngine.Debug.LogError("modelLoader is null.");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"Kinect loop failed: {ex.Message}");
        }
    }

    private Vector3[] FilterByPixelRange(Vector3[] points, Short3[] xyzArray, int[] pixelRangeI, int[] pixelRangeJ, int width, int height)
    {
        Vector3[] filteredPoints = new Vector3[points.Length];
        int index = 0;

        for (int j = 0; j < height; j++)
        {
            for (int i = 0; i < width; i++)
            {
                int idx = j * width + i;
                if (i >= pixelRangeI[0] && i <= pixelRangeI[1] && j >= pixelRangeJ[0] && j <= pixelRangeJ[1])
                {
                    if ((i <= pixelRangeI[2] | i >= pixelRangeI[3]) | (i >= pixelRangeI[2] && i <= pixelRangeI[3] && (j <= pixelRangeJ[2] | j >= pixelRangeJ[3])))
                    {
                        filteredPoints[index++] = points[idx];
                    }
                }
            }
        }

        Array.Resize(ref filteredPoints, index);
        return filteredPoints;
    }

    private void ApplyRotation(Vector3[] points, Vector3 rotationAngles)
    {
        Quaternion rotation = Quaternion.Euler(rotationAngles);
        Matrix4x4 rotationMatrix = Matrix4x4.Rotate(rotation);

        for (int i = 0; i < points.Length; i++)
        {
            points[i] = rotationMatrix.MultiplyPoint3x4(points[i]);
        }
    }

    private Vector3[] FilterPoints(Vector3[] points, Vector3 xRange, Vector3 yRange, Vector3 zRange)
    {
        return Array.FindAll(points, p =>
            p.x >= xRange.x && p.x <= xRange.y &&
            p.y >= yRange.x && p.y <= yRange.y &&
            p.z >= zRange.x && p.z <= zRange.y
        );
    }

    private Vector3[] NormalizePointCloud(Vector3[] points)
    {
        // Compute the centroid
        Vector3 centroid = new Vector3(
            points.Average(p => p.x),
            points.Average(p => p.y),
            points.Average(p => p.z)
        );

        // Center the points to the centroid
        for (int i = 0; i < points.Length; i++)
        {
            points[i] -= centroid;
        }

        // Find the maximum distance from the origin
        float maxDistance = points.Max(p => p.magnitude);

        // Normalize points by dividing by the maximum distance
        for (int i = 0; i < points.Length; i++)
        {
            points[i] /= maxDistance;
        }

        return points;
    }

    private float[] ConvertToFloatArray(Vector3[] points)
    {
        float[] result = new float[points.Length * 3];
        for (int i = 0; i < points.Length; i++)
        {
            result[i * 3] = points[i].x;
            result[i * 3 + 1] = points[i].y;
            result[i * 3 + 2] = points[i].z;
        }
        return result;
    }

    private void UpdateVertices(float[] outputData)
    {
        Stopwatch stopwatch = new Stopwatch();

        stopwatch.Start(); // 시간 측정 시작
        using (FileStream fs = new FileStream(cubeFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            fs.Seek(0, SeekOrigin.Begin);
            for (int i = 0; i < nonZeroIndices.Count; i++)
            {
                if (i * 3 + 2 < outputData.Length)
                {
                    byte[] newData1 = BitConverter.GetBytes(outputData[i * 3]);
                    byte[] newData2 = BitConverter.GetBytes(outputData[i * 3 + 1]);
                    byte[] newData3 = BitConverter.GetBytes(outputData[i * 3 + 2]);
                    fs.Seek(12 * nonZeroIndices[i], SeekOrigin.Begin);
                    fs.Write(newData1, 0, 4);
                    fs.Seek(12 * nonZeroIndices[i] + 4, SeekOrigin.Begin);
                    fs.Write(newData2, 0, 4);
                    fs.Seek(12 * nonZeroIndices[i] + 8, SeekOrigin.Begin);
                    fs.Write(newData3, 0, 4);
                }
            }
            fs.Flush();
        }
        stopwatch.Stop();

        // 실행 시간을 로그에 출력
        string logPath = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\Data\\vertices.txt";
        using (StreamWriter writer = new StreamWriter(logPath, true)) // 파일이 존재하면 끝에 추가
        {
            writer.WriteLine(stopwatch.ElapsedMilliseconds);
        }
        AssetDatabase.Refresh();
    }

    void VisualizePoints(float[] outputData, int numPoints, int numDimensions)
    {
        // 기존 포인트 삭제
        foreach (Transform child in pointParent)
        {
            Destroy(child.gameObject);
        }

        for (int i = 0; i < numPoints; i++)
        {
            float x = outputData[i * numDimensions];
            float y = outputData[i * numDimensions + 1];
            float z = outputData[i * numDimensions + 2];

            Vector3 position = new Vector3(x, y, z);
            Instantiate(pointPrefab, position, Quaternion.identity, pointParent);
        }
    }

    void OnDestroy()
    {
        // 초기 값을 계속 보존
        using (FileStream fs = new FileStream(cubeFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            fs.Seek(0, SeekOrigin.Begin);
            for (int i = 0; i < verticesCount; i++)
            {
                byte[] newData1 = BitConverter.GetBytes(floatData[3 * i]);
                byte[] newData2 = BitConverter.GetBytes(floatData[3 * i + 1]);
                byte[] newData3 = BitConverter.GetBytes(floatData[3 * i + 2]);
                fs.Seek(12 * i, SeekOrigin.Begin);
                fs.Write(newData1, 0, 4);
                fs.Seek(12 * i + 4, SeekOrigin.Begin);
                fs.Write(newData2, 0, 4);
                fs.Seek(12 * i + 8, SeekOrigin.Begin);
                fs.Write(newData3, 0, 4);
            }
            fs.Flush();
        }

        // Kinect 리소스 정리
        if (kinect != null)
        {
            kinect.StopCameras();
            kinect.Dispose();
            UnityEngine.Debug.Log("Kinect disposed.");
        }
    }
}
