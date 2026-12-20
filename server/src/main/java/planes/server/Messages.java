package planes.server;

import com.google.gson.JsonObject;

/** Small helpers for building outgoing messages. */
final class Messages {
    private Messages() { }

    static JsonObject of(String type) {
        JsonObject o = new JsonObject();
        o.addProperty("type", type);
        return o;
    }

    static JsonObject error(String text) {
        JsonObject o = of("error");
        o.addProperty("message", text);
        return o;
    }

    static JsonObject notice(String title, String text, String level) {
        JsonObject o = of("message");
        o.addProperty("title", title);
        o.addProperty("text", text);
        o.addProperty("level", level);
        return o;
    }
}
