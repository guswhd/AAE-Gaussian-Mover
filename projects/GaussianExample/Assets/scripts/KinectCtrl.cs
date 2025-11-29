using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Microsoft.Azure.Kinect.Sensor;

public class KinectPointCloudVisualizer : MonoBehaviour
{
    private Device kinect;
    private Transformation transformation;
    private Vector3 rotationAngles;  // 회전 각도 (Euler angles)
    private int[] pixelRangeI;
    private int[] pixelRangeJ;
    private Vector3 xRange;
    private Vector3 yRange;
    private Vector3 zRange;
    private Mesh pointCloudMesh;
    private Vector3[] pointCloudVertices;
    private int[] pointCloudIndices;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Vector3[] pointsToUpdate;
    private bool updateMesh;

    void Start()
    {
        try
        {
            // 회전 각도 설정 (예: x축, y축, z축 각 30도씩 회전)
            rotationAngles = new Vector3(0, 0, 0);

            // 픽셀 범위 설정
            pixelRangeI = new int[] { 157, 203, 167, 193 };
            pixelRangeJ = new int[] { 117, 150, 127, 146 };

            // x, y, z 범위 설정
            xRange = new Vector3(-40, 40);
            yRange = new Vector3(-40, 40);
            zRange = new Vector3(0.4f, 0.53f);

            InitKinect();
            InitMesh();

            Task.Run(() => KinectLoop());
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

    private void InitMesh()
    {
        GameObject pointCloudObject = new GameObject("PointCloud");
        meshFilter = pointCloudObject.AddComponent<MeshFilter>();
        meshRenderer = pointCloudObject.AddComponent<MeshRenderer>();
        meshRenderer.material = new Material(Shader.Find("Standard"));

        pointCloudMesh = new Mesh();
        meshFilter.mesh = pointCloudMesh;
    }

    private async Task KinectLoop()
    {
        try
        {
            while (true)
            {
                using (Capture capture = await Task.Run(() => kinect.GetCapture()).ConfigureAwait(true))
                {
                    if (capture.Depth != null)
                    {
                        // Depth 이미지를 XYZ 포인트 클라우드로 변환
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
                        // Mesh 업데이트를 위한 데이터 설정
                        lock (this)
                        {
                            pointsToUpdate = points;
                            updateMesh = true;
                        }
                    }
                }
                await Task.Delay(33);  // 30FPS로 업데이트 (1000ms / 30 = 33ms)
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"Kinect loop failed: {ex.Message}");
        }
        finally
        {
            kinect.StopCameras();
            Debug.Log("Kinect cameras stopped.");
        }
    }

    void Update()
    {
        if (updateMesh)
        {
            lock (this)
            {
                UpdateMesh(pointsToUpdate);
                updateMesh = false;
            }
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
                    if ((i <= pixelRangeI[2] | i >= pixelRangeI[3])|(i >= pixelRangeI[2] && i <= pixelRangeI[3] && (j <= pixelRangeJ[2] | j >= pixelRangeJ[3])))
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

    private void UpdateMesh(Vector3[] points)
    {
        pointCloudVertices = points;
        pointCloudIndices = Enumerable.Range(0, points.Length).ToArray();

        pointCloudMesh.Clear();
        pointCloudMesh.vertices = pointCloudVertices;
        pointCloudMesh.SetIndices(pointCloudIndices, MeshTopology.Points, 0);
        pointCloudMesh.RecalculateBounds();
        meshFilter.mesh = pointCloudMesh;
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
