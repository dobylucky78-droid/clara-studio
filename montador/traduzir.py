"""Clara Studio: tradutor português -> inglês para o gerador de ilustrações (15/12/2026).
Roda no próprio computador: CTranslate2 + SentencePiece com o modelo pt->en do Argos Translate (MIT / CC0).
Uso: python -I traduzir.py <pasta do modelo>   — lê uma linha JSON {"t": "..."} por vez e responde {"en": "..."}.
"""
import json
import sys


def main():
    pasta = sys.argv[1]
    import ctranslate2
    import sentencepiece as spm
    sp = spm.SentencePieceProcessor(model_file=pasta + "/sentencepiece.model")
    tr = ctranslate2.Translator(pasta + "/model", device="cpu", inter_threads=1, intra_threads=4)
    print(json.dumps({"pronto": True}), flush=True)
    for linha in sys.stdin:
        linha = linha.strip()
        if not linha:
            continue
        try:
            texto = json.loads(linha).get("t", "")
            r = tr.translate_batch([sp.encode(texto, out_type=str)], beam_size=4, max_decoding_length=256)
            en = "".join(r[0].hypotheses[0]).replace("▁", " ").strip()
            print(json.dumps({"en": en}, ensure_ascii=False), flush=True)
        except Exception as e:  # responde sempre uma linha, para o Studio não ficar esperando
            print(json.dumps({"erro": str(e)}, ensure_ascii=False), flush=True)


if __name__ == "__main__":
    main()
