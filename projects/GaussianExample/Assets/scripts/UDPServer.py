{
 "cells": [
  {
   "cell_type": "code",
   "execution_count": 1,
   "metadata": {},
   "outputs": [
    {
     "name": "stdout",
     "output_type": "stream",
     "text": [
      "UDP 서버 시작, 포트 12345에서 데이터 수신 대기 중...\n",
      "Received 17 bytes from ('127.0.0.1', 56132)\n",
      "Hello from Unity!\n",
      "Sent 17 bytes back to ('127.0.0.1', 56132)\n"
     ]
    }
   ],
   "source": [
    "import socket\n",
    "\n",
    "def udp_server():\n",
    "    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)  # UDP 소켓 생성\n",
    "    server_address = ('localhost', 12345)\n",
    "    sock.bind(server_address)  # 주소에 소켓 바인딩\n",
    "\n",
    "    print(\"UDP 서버 시작, 포트 12345에서 데이터 수신 대기 중...\")\n",
    "\n",
    "    while True:\n",
    "        data, address = sock.recvfrom(4096)  # 클라이언트로부터 데이터 수신\n",
    "        print(f\"Received {len(data)} bytes from {address}\")\n",
    "        print(data.decode())\n",
    "\n",
    "        if data:\n",
    "            sent = sock.sendto(data, address)  # 데이터를 클라이언트로 에코 백\n",
    "            print(f\"Sent {sent} bytes back to {address}\")\n",
    "\n",
    "if __name__ == '__main__':\n",
    "    udp_server()"
   ]
  }
 ],
 "metadata": {
  "kernelspec": {
   "display_name": "base",
   "language": "python",
   "name": "python3"
  },
  "language_info": {
   "codemirror_mode": {
    "name": "ipython",
    "version": 3
   },
   "file_extension": ".py",
   "mimetype": "text/x-python",
   "name": "python",
   "nbconvert_exporter": "python",
   "pygments_lexer": "ipython3",
   "version": "3.11.7"
  }
 },
 "nbformat": 4,
 "nbformat_minor": 2
}
