// Optional ultra-lightweight Node.js WebSocket relay for Spacewalk classroom play
// Usage: npm install ws && node spacewalk-relay.js
// Connect VR phones & projector tablet to ws://<LAPTOP_IP>:2567

const { WebSocketServer } = require("ws");
const PORT = process.env.PORT || 2567;
const wss = new WebSocketServer({ port: PORT });

console.log(`[Spacewalk Relay] Listening on ws://0.0.0.0:${PORT}`);

wss.on("connection", (ws) => {
  ws.on("message", (data) => {
    const text = data.toString();
    for (const client of wss.clients) {
      if (client !== ws && client.readyState === 1) {
        client.send(text);
      }
    }
  });
});
