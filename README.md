# quicksheet-gh-trends

A [QuickSheet](https://github.com/cemheren/QuickSheet) extension that shows GitHub trending repositories directly in your spreadsheet cells.

## Install

Type in any QuickSheet cell:
```
ext: github:Deskworks/quicksheet-gh-trends
```

## Usage

| Cell input | Output |
|---|---|
| `ghtrend: python` | Today's trending Python repos |
| `ghtrend: rust` | Today's trending Rust repos |
| `ghtrend: javascript` | Today's trending JavaScript repos |
| `ghtrend: all` | Today's overall trending repos |

Output fills adjacent cells with: **Repo**, **⭐ Stars**, **🍴 Forks**, **Language**, **Description**

## Example

```
ghtrend: python
→ Row 0: Repo | ⭐ Stars | 🍴 Forks | Lang | Description
→ Row 1: user/amazing-ml | 1,245 | 89 | Python | A machine learning framework...
→ Row 2: org/fast-api-ext | 892 | 45 | Python | FastAPI extensions...
...
```

## Requirements

- .NET 9 SDK
- Internet access (fetches github.com/trending)
- No API key needed

## License

MIT
