# Receipt evaluation

Reads a folder of receipt photos the way the app does, to compare prompt, model or setting changes by hand. It sends
Ollama the same request as `OllamaReceiptReader`: the instructions and JSON schema embedded in the server
(`server/MyGroceries.Api/Features/Receipts/Services/ReceiptReadingInstructions.txt` and `ReceiptReadingSchema.json`, read
straight from the repo), the photo upright, at most 2000 px on its longest side and re-encoded as JPEG quality 85 (as the
client does), `stream: false`, `temperature: 0`, and `num_ctx` / `num_predict`.

```
pip install -r requirements.txt
python receipt_eval.py <photo folder> <output folder> [--ollama URL] [--model NAME] [--num-ctx N] [--num-predict N]
```

Defaults match the app: `--model qwen2.5vl:7b`, `--num-ctx 16384`, `--num-predict 4096`, `--ollama http://127.0.0.1:11435`.
Each photo gets `<photo>.json` in the output folder (raw answer, parsed JSON when it parses, `done_reason`,
`prompt_eval_count`, `eval_count`, seconds) and one summary line on screen. A read takes from under a minute to a few.

The output holds what is printed on your receipts: the script refuses an output folder inside the repo
(`tools/receipt-eval/out/` is also git-ignored). Never commit photos or results.

## Reaching Ollama

The compose file does not publish Ollama's port. Start a temporary forwarder, and stop it afterwards:

```
docker run --rm -d --name ollama-probe --network mygroceries_default -p 127.0.0.1:11435:11435 alpine/socat tcp-listen:11435,fork,reuseaddr tcp:ollama:11434
docker stop ollama-probe
```
