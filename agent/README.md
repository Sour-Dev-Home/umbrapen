# Umbrapen Windows agent

Receives pen samples from the iPad and gives them to Windows as a real pen. So far it holds only the first piece of
the protocol logic; nothing listens on the network.

Needs the .NET SDK version in `global.json`. From the repository root, in Git Bash:

```bash
bash scripts/check.sh agent
```
