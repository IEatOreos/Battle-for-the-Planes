package planes.server;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import com.google.gson.JsonObject;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.io.Writer;
import java.net.Socket;
import java.nio.charset.StandardCharsets;

/**
 * One connected client (the Unity game). Messages are JSON objects, one per line (NDJSON), UTF-8.
 * See protocol/README.md.
 */
public final class Connection {
    static final Gson GSON = new GsonBuilder().disableHtmlEscaping().serializeNulls().create();

    private final Socket socket;
    private final BufferedReader in;
    private final Writer out;
    private volatile boolean open = true;

    Connection(Socket socket) throws IOException {
        this.socket = socket;
        socket.setTcpNoDelay(true);
        this.in = new BufferedReader(new InputStreamReader(socket.getInputStream(), StandardCharsets.UTF_8));
        this.out = new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.UTF_8);
    }

    /** Blocks until the next message arrives. Returns null when the client disconnects. */
    JsonObject read() {
        try {
            while (open) {
                String line = in.readLine();
                if (line == null) {
                    break;
                }
                line = line.trim();
                if (line.isEmpty()) {
                    continue;
                }
                try {
                    return GSON.fromJson(line, JsonObject.class);
                } catch (RuntimeException ex) {
                    send(Messages.error("Could not parse message: " + ex.getMessage()));
                }
            }
        } catch (IOException ignored) {
            // treated as a disconnect
        }
        close();
        return null;
    }

    public synchronized void send(JsonObject message) {
        if (!open) {
            return;
        }
        try {
            out.write(GSON.toJson(message));
            out.write('\n');
            out.flush();
        } catch (IOException ex) {
            close();
        }
    }

    public boolean isOpen() {
        return open;
    }

    void close() {
        open = false;
        try {
            socket.close();
        } catch (IOException ignored) {
        }
    }
}
