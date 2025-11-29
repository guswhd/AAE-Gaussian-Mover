using System.Net;
using System.Net.Sockets;
using System.Text;
using System;
using UnityEngine;

public class UDPClient : MonoBehaviour
{
    private static int localPort;
    private string serverIP = "127.0.0.1";
    private int serverPort = 12345;
    private UdpClient client;

    void Start()
    {
        client = new UdpClient();
        SendData("Hello from Unity!");
    }

    void SendData(string message)
    {
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(message);
            client.Send(data, data.Length, serverIP, serverPort);  // 서버로 데이터 전송
            Debug.Log("Data sent to server");

            IPEndPoint anyIP = new IPEndPoint(IPAddress.Any, 0);
            byte[] receivedData = client.Receive(ref anyIP);  // 서버로부터 데이터 수신
            string receivedText = Encoding.UTF8.GetString(receivedData);
            Debug.Log("Received: " + receivedText);
        }
        catch (Exception e)
        {
            Debug.Log(e.ToString());
        }
    }

    void OnDestroy()
    {
        client.Close();
    }
}
