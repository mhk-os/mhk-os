# AI agents

An AI agent can help you with a mod. It can fill in definitions, place objects in a scene, start a build and read the errors in the Console.

An agent can't see into Unity by itself. It needs a tool that connects it to the editor. The mod template already contains one, called [MCP for Unity](https://github.com/CoplayDev/unity-mcp). The team uses it for the game and its mods.

## Connect an agent

1. Install [uv](https://docs.astral.sh/uv/). MCP for Unity uses it to start its server.
2. Open your mod in Unity and choose `Window > MCP for Unity > Toggle MCP Window`.
3. Start the server in that window. It runs on your computer at `http://127.0.0.1:8080`.
4. Start your agent in the folder of the mod. The file `.mcp.json` in the template tells it where the server is. If your agent doesn't read that file, choose the agent in the MCP window to set it up.

Keep Unity open while the agent works.

MCP for Unity isn't the only way. You can use any other tool that makes a Unity project accessible to an agent. To remove MCP for Unity, delete the line with `com.coplaydev.unity-mcp` from `Packages/manifest.json`.

## Give it the docs

The docs are also made for agents:

- [llms.txt](https://moorhuhn-os.github.io/mh-os/llms.txt) lists all pages with a short description.
- Every page is available as Markdown. Replace `.html` with `.md` in its address.

Tell your agent to read `llms.txt` first. A good start is a prompt like this:

```text
Read https://moorhuhn-os.github.io/mh-os/llms.txt and the pages of the tutorial.
Then add a powerup to this mod that shrinks the kart in front of me.
```

## Check its work

- Save your project with Git before the agent starts, so that you can go back.
- Test the mod in the game yourself. An agent can't tell whether a track is fun.
- Make sure that you may share every model, texture and sound it adds.
