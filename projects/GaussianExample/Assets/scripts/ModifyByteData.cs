using System;
using UnityEditor;
using UnityEngine;
using System.IO;

public class ModifyByteData : MonoBehaviour
{
    public string bytesFilePath1; // point_cloud (1)_pos.bytes 파일 경로
    public string bytesFilePath2; // point_cloud (1)_pos.bytes 파일 경로
    public int dataOffset; // 수정할 데이터의 시작 위치(바이트 단위)
    public int dataSize; // 수정할 데이터 크기(바이트 단위)

    void Update()
    {
        // 키보드 입력을 확인하여 데이터 수정 메서드를 호출합니다.
        if (Input.GetKeyDown(KeyCode.Space))
        {
            ModifyDataOnKeyPress();
        }
    }

    // 키보드 입력이 감지되면 호출되는 메서드
    /*void ModifyDataOnKeyPress()
    {
        try
        {
            // point_cloud (1)_pos.bytes 파일을 엽니다.
            using (FileStream fs = new FileStream(bytesFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                // 데이터를 읽어옵니다.
                byte[] data = new byte[dataSize];
                fs.Seek(dataOffset, SeekOrigin.Begin);
                fs.Read(data, 0, dataSize);

                // 수정할 새로운 데이터를 생성합니다.
                byte[] newData = CreateNewData(data);

                // 파일의 해당 위치에 수정된 데이터를 씁니다.
                fs.Seek(dataOffset, SeekOrigin.Begin);
                fs.Write(newData, 0, dataSize);

                Debug.Log("Data modified successfully.");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("An error occurred while modifying data: " + ex.Message);
        }
    }*/
    void ModifyDataOnKeyPress()
    {
        try
        {
            // point_cloud (1)_pos.bytes 파일을 엽니다.
            using (FileStream fs = new FileStream(bytesFilePath1, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                // 데이터를 읽어옵니다.
                byte[] data = new byte[dataSize];
                fs.Seek(dataOffset, SeekOrigin.Begin);
                fs.Read(data, 0, dataSize);

                // 4바이트씩 끊어서 데이터를 읽고 실수로 변환합니다.
                for (int i = 0; i < dataSize; i += 4)
                {
                    // 바이트를 실수로 변환합니다.
                    float floatValue = BitConverter.ToSingle(data, i);

                    // 수정할 새로운 데이터를 생성합니다.
                    float newFloatValue = CreateNewData(floatValue);

                    // 수정된 실수를 다시 바이트 배열로 변환합니다.
                    byte[] newData = BitConverter.GetBytes(newFloatValue);

                    // 파일의 해당 위치에 수정된 데이터를 씁니다.
                    fs.Seek(dataOffset + i, SeekOrigin.Begin);
                    fs.Write(newData, 0, 4);
                }
                AssetDatabase.Refresh();
                Debug.Log("Data modified successfully.");
            }
         
        }
        catch (Exception ex)
        {
            Debug.LogError("An error occurred while modifying data: " + ex.Message);
        }
    }


    // 수정할 새로운 데이터를 생성하는 메서드
    float CreateNewData(float originalData)
    {
      
        return originalData + 10;
    }
}
