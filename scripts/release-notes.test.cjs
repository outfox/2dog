const assert = require("node:assert/strict");
const { test } = require("node:test");
const { discordMessage } = require("./release-notes.cjs");

test("short notes follow the NuGet version heading verbatim", () => {
    const form = discordMessage("v4.8.0.225-rc1", "## Changes\nHello @everyone");
    assert.deepEqual(JSON.parse(form.get("payload_json")), {
        content: "# New Version 4.8.0.225-rc1\n\n## Changes\nHello @everyone",
        allowed_mentions: { parse: [] },
    });
});

test("long notes keep the heading and fit in one post", async () => {
    for (const length of [4096, 4097]) {
        const notes = "x".repeat(length);
        const form = discordMessage("v4.7.2.225", notes);
        const { content, embeds } = JSON.parse(form.get("payload_json"));
        assert.equal(content, "# New Version 4.7.2.225");
        if (length === 4096) assert.deepEqual(embeds, [{ description: notes }]);
        else assert.equal(await form.get("files[0]").text(), notes);
    }
});
