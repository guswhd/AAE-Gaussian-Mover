using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
//

public class CubeRotate : MonoBehaviour
{
    private string cubeFilePath = "F:\\UnityGaussianSplatting\\projects\\GaussianExample\\Assets\\GaussianAssets\\cube-only_pos.bytes";
    private Vector3 rotationAngles;
    private float[] floatData;
    private Vector3[] vertices;
    private int floatCount;
    private int verticesCount;

    void Start()
    {
        try
        {
            // 회전 각도 설정 (예: x축, y축, z축 각 30도씩 회전)
            rotationAngles = new Vector3(119.443f, -14.94098f, 2.348007f);

            // cube-only_pos.bytes 파일 초기화
            InitCubeFile();

            // 점 데이터를 회전
            RotatePoints();

            // 회전된 점 데이터를 파일에 저장
            SaveCubeFile();
        }
        catch (Exception ex)
        {
            Debug.LogError($"Initialization failed: {ex.Message}");
        }
    }

    private void InitCubeFile()
    {
        using (FileStream fs = new FileStream(cubeFilePath, FileMode.Open, FileAccess.Read))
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
        Debug.Log("Cube file initialized successfully.");
    }

    private void RotatePoints()
    {
        Quaternion rotation = Quaternion.Euler(rotationAngles);
        Matrix4x4 rotationMatrix = Matrix4x4.Rotate(rotation);

        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = rotationMatrix.MultiplyPoint3x4(vertices[i]);
        }

        Debug.Log("Points rotated successfully.");
    }

    private void SaveCubeFile()
    {
        using (FileStream fs = new FileStream(cubeFilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
        {
            for (int j = 0; j < verticesCount; j++)
            {
                floatData[3 * j] = vertices[j].x;
                floatData[3 * j + 1] = vertices[j].y;
                floatData[3 * j + 2] = vertices[j].z;
            }

            byte[] byteData = new byte[floatData.Length * 4];
            Buffer.BlockCopy(floatData, 0, byteData, 0, byteData.Length);

            fs.Write(byteData, 0, byteData.Length);
            fs.Flush();
        }
        Debug.Log("Cube file saved successfully.");
    }
}
