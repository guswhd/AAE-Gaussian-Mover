/*using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Microsoft.Azure.Kinect.Sensor;

public class KinectPointCloudToModel : MonoBehaviour
{
    private Device kinect;
    private Transformation transformation;
    private Vector3 rotationAngles;
    private int[] pixelRangeI;
    private int[] pixelRangeJ;
    private Vector3 xRange;
    private Vector3 yRange;
    private Vector3 zRange;
    private ONNXModelLoader modelLoader;
    private HashSet<int> updateIndices;

    public string maskFilePath; // mask.bin 파일 경로
    public string verticesFilePath; // cube-only_pos.bytes 파일 경로

    void Start()
    {
        try
        {
            rotationAngles = new Vector3(0, 0, 0);
            pixelRangeI = new int[] { 0, 1000 };
            pixelRangeJ = new int[] { 235, 308 };
            xRange = new Vector3(-5, 5);
            yRange = new Vector3(-5, 5);
            zRange = new Vector3(-5, 5);

            InitKinect();
            LoadUpdateIndices("F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\Data\\" + maskFilePath);

            modelLoader = GetComponent<ONNXModelLoader>();
            if (modelLoader == null)
            {
                Debug.LogError("ONNXModelLoader component not found! Make sure the ONNXModelLoader script is attached to the same GameObject.");
                return;
            }

            modelLoader.Initialize();
            StartCoroutine(KinectLoop());
        }
        catch (Exception ex)
        {
            Debug.LogError($"Initialization failed: {ex.Message}");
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
        Debug.Log("Kinect initialized successfully.");
    }

    private void LoadUpdateIndices(string filePath)
    {
        updateIndices = new HashSet<int>();
        using (BinaryReader reader = new BinaryReader(File.Open(filePath, FileMode.Open)))
        {
            while (reader.BaseStream.Position != reader.BaseStream.Length)
            {
                int index = reader.ReadInt32();
                updateIndices.Add(index);
            }
        }
    }

    private IEnumerator KinectLoop()
    {
        while (true)
        {
            try
            {
                using (Capture capture = kinect.GetCapture())
                {
                    if (capture.Depth != null)
                    {
                        Image xyzImage = transformation.DepthImageToPointCloud(capture.Depth);
                        Short3[] xyzArray = xyzImage.GetPixels<Short3>().ToArray();

                        Vector3[] points = new Vector3[xyzArray.Length];
                        for (int i = 0; i < xyzArray.Length; i++)
                        {
                            points[i] = new Vector3(xyzArray[i].X * 0.001f, xyzArray[i].Y * 0.001f, xyzArray[i].Z * 0.001f);
                        }

                        points = FilterByPixelRange(points, xyzArray, pixelRangeI, pixelRangeJ, xyzImage.WidthPixels, xyzImage.HeightPixels);
                        ApplyRotation(points, rotationAngles);
                        points = FilterPoints(points, xRange, yRange, zRange);
                        points = NormalizePointCloud(points);

                        List<Vector3> filteredPoints = new List<Vector3>();
                        for (int i = 0; i < points.Length; i++)
                        {
                            if (updateIndices.Contains(i))
                            {
                                filteredPoints.Add(points[i]);
                            }
                        }

                        if (filteredPoints.Count > 0)
                        {
                            float[] inputArray = ConvertToFloatArray(filteredPoints.ToArray());
                            float[] outputData = modelLoader.RunModel(inputArray, filteredPoints.Count, 3);
                            UpdateVertices(outputData, filteredPoints.Count);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"Kinect loop failed: {ex.Message}");
            }

            yield return new WaitForSeconds(1.0f);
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
                    filteredPoints[index++] = points[idx];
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
            p.z >= zRange.x && p.z <= zRange.z
        );
    }

    private Vector3[] NormalizePointCloud(Vector3[] points)
    {
        Vector3 centroid = new Vector3(
            points.Average(p => p.x),
            points.Average(p => p.y),
            points.Average(p => p.z)
        );

        for (int i = 0; i < points.Length; i++)
        {
            points[i] -= centroid;
        }

        float maxDistance = points.Max(p => p.magnitude);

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

    private void UpdateVertices(float[] outputData, int numPoints)
    {
        string path = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\" + verticesFilePath;
        int floatCount = numPoints * 3;
        int verticesCount = floatCount / 3;

        try
        {
            using (FileStream fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                byte[] byteData = new byte[fs.Length];
                fs.Read(byteData, 0, byteData.Length);

                float[] floatData = new float[byteData.Length / 4];
                Buffer.BlockCopy(byteData, 0, floatData, 0, byteData.Length);

                for (int i = 0; i < verticesCount; i++)
                {
                    if (updateIndices.Contains(i))
                    {
                        floatData[i * 3] = outputData[i * 3];
                        floatData[i * 3 + 1] = outputData[i * 3 + 1];
                        floatData[i * 3 + 2] = outputData[i * 3 + 2];
                    }
                }

                fs.Seek(0, SeekOrigin.Begin);
                byte[] newByteData = new byte[floatData.Length * 4];
                Buffer.BlockCopy(floatData, 0, newByteData, 0, newByteData.Length);
                fs.Write(newByteData, 0, newByteData.Length);
                fs.Flush();
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("An error occurred while updating vertices: " + ex.Message);
        }
    }

    private void OnDestroy()
    {
        if (kinect != null)
        {
            kinect.StopCameras();
            kinect.Dispose();
            Debug.Log("Kinect disposed.");
        }
    }
}
*/


using System;
using System.Collections;
using System.Linq; // LINQ 사용
using UnityEngine;
using Microsoft.Azure.Kinect.Sensor;

public class KinectPointCloudToModel : MonoBehaviour
{
    private Device kinect;
    private Transformation transformation;
    private Vector3 rotationAngles;  // 회전 각도 (Euler angles)
    private int[] pixelRangeI;
    private int[] pixelRangeJ;
    private Vector3 xRange;
    private Vector3 yRange;
    private Vector3 zRange;
    private ONNXModelLoader modelLoader;  // ONNX 모델 로더

    public GameObject pointPrefab;
    public Transform pointParent;

    void Start()
    {
        try
        {
            // 회전 각도 설정 (예: x축, y축, z축 각 30도씩 회전)
            rotationAngles = new Vector3(0, 0, 0);

            // 픽셀 범위 설정
            pixelRangeI = new int[] { 157, 203 };
            pixelRangeJ = new int[] { 117, 155 };

            // x, y, z 범위 설정
            xRange = new Vector3(-40, 40);
            yRange = new Vector3(-40, 40);
            zRange = new Vector3(0.45f, 0.51f);

            InitKinect();

            // ONNX 모델 로더 초기화
            modelLoader = GetComponent<ONNXModelLoader>();
            if (modelLoader == null)
            {
                Debug.LogError("ONNXModelLoader component not found! Make sure the ONNXModelLoader script is attached to the same GameObject.");
                return;
            }

            // Barracuda 초기화
            modelLoader.Initialize();

            // KinectLoop 호출을 메인 스레드에서 수행
            StartCoroutine(KinectLoop());
        }
        catch (Exception ex)
        {
            Debug.LogError($"Initialization failed: {ex.Message}");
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
        Debug.Log("Kinect initialized successfully.");
    }

    private IEnumerator KinectLoop()
    {
        while (true)
        {
            try
            {
                using (Capture capture = kinect.GetCapture())
                {
                    if (capture.Depth != null)
                    {
                        // Depth 이미지를 XYZ 포인트 클라우드로 변환
                        Image xyzImage = transformation.DepthImageToPointCloud(capture.Depth);
                        Short3[] xyzArray = xyzImage.GetPixels<Short3>().ToArray();

                        Vector3[] points = new Vector3[xyzArray.Length];
                        for (int i = 0; i < xyzArray.Length; i++)
                        {
                            points[i] = new Vector3(xyzArray[i].X * 0.001f, xyzArray[i].Y * 0.001f, xyzArray[i].Z * 0.001f);
                        }

                        // 픽셀 범위 필터링
                        points = FilterByPixelRange(points, xyzArray, pixelRangeI, pixelRangeJ, xyzImage.WidthPixels, xyzImage.HeightPixels);

                        // 회전 적용
                        ApplyRotation(points, rotationAngles);

                        // x, y, z 범위 필터링
                        points = FilterPoints(points, xRange, yRange, zRange);

                        // 포인트 정규화
                        points = NormalizePointCloud(points);

                        // 모델에 포인트 클라우드 데이터를 넣어 실행
                        if (modelLoader != null)
                        {
                            float[] inputArray = ConvertToFloatArray(points);
                            float[] outputData = modelLoader.RunModel(inputArray, points.Length, 3);

                            // 출력 데이터를 포인트로 시각화
                            VisualizePoints(outputData, outputData.Length, 3);
                        }
                        else
                        {
                            Debug.LogError("modelLoader is null.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"Kinect loop failed: {ex.Message}");
            }

            // 1초 대기하여 1초에 한 번 데이터 처리
            yield return new WaitForSeconds(0.1f);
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
                    filteredPoints[index++] = points[idx];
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

    private void OnDestroy()
    {
        if (kinect != null)
        {
            kinect.StopCameras();
            kinect.Dispose();
            Debug.Log("Kinect disposed.");
        }
    }
}
