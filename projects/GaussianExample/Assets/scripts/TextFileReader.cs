using System;
using System.IO;
using UnityEngine;

public class TextFileReader : MonoBehaviour
{
    public string filePath = "Assets/Data/output.txt";

    public float[,,] ReadDataFromFile()
    {
        try
        {
            string[] lines = File.ReadAllLines(filePath);
            int numSamples = 5; // 데이터 개수
            int numPoints = 14538; // 점 개수
            int numDimensions = 3; // 차원

            float[,,] data = new float[numSamples, numPoints, numDimensions];

            for (int i = 0; i < numSamples; i++)
            {
                string[] values = lines[i].Split(' ');
                for (int j = 0; j < numPoints; j++)
                {
                    for (int k = 0; k < numDimensions; k++)
                    {
                        int index = (j * numDimensions) + k;
                        if (float.TryParse(values[index], out float result))
                        {
                            data[i, j, k] = result;
                        }
                        else
                        {
                            Debug.LogError($"Error parsing value '{values[index]}' at sample {i + 1}, point {j + 1}, dimension {k + 1}");
                            return null;
                        }
                    }
                }
            }

            return data;
        }
        catch (Exception ex)
        {
            Debug.LogError($"Error reading data from file: {ex.Message}");
            return null;
        }
    }

    void Start()
    {
        float[,,] data = ReadDataFromFile();

        if (data != null)
        {
            // 데이터 출력 테스트
            Debug.Log("텍스트 파일 데이터 로드 완료");
            Debug.Log($"데이터 크기: {data.GetLength(0)} x {data.GetLength(1)} x {data.GetLength(2)}");
        }
        else
        {
            Debug.LogError("데이터를 로드하는 동안 오류가 발생했습니다.");
        }
    }
}
