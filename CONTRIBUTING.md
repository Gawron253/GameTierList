# Contributing

Thanks for helping. For anything larger than a small fix, open an issue first so we can agree on the approach.

## Set up

Follow [Build from source](README.md#build-from-source). Work in `game/`. The solution at the top level is an archived version and is not maintained.

## Before you open a pull request

- Run `dotnet test --solution GameTierList.slnx` from `game/`. Warnings are treated as errors.
- Add a test for any change in behavior. Tests must run offline with invented games and fake HTTP responses.
- Keep the [network and data rules](AGENTS.md#boundaries). In short, nothing goes online without a click, and nothing is sent beyond what the README lists.
- Update the [user guide](docs/GUIDE.md) if users will notice the change.

## Reporting a bug

Say which version you use, what you did and what happened. **Do not post your Replay link, saved Replay page, project file or API key.** They can identify you or reveal what you play. A screenshot with the private parts covered is fine.
