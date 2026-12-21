"""
将 arena-card-diy/studio/index.html 及其引用的本地 .css / .js 拆分文件自动内联为单页 HTML，
再安全压缩（CSS/JS/HTML 精简 + Raw DEFLATE-9）为纯字节数组嵌入 arena-card-diy/src/Game/WorkbenchHtmlAsset.cs，
运行时直接复用前置 CardDiy.Core.ManagedInflate.DecompressRaw 解压并缓存，
相比旧版 UTF-16 Base64 体积骤降 85%+。
"""
import os
import re
import zlib

ROOT = os.path.dirname(os.path.abspath(__file__))
STUDIO_DIR = os.path.join(ROOT, "studio")
HTML_PATH = os.path.join(STUDIO_DIR, "index.html")
OUT_PATH = os.path.join(ROOT, "src", "Game", "WorkbenchHtmlAsset.cs")


def _resolve_studio_asset(rel_path):
    if re.match(r"^(?:https?:|data:|//)", rel_path, flags=re.IGNORECASE):
        raise ValueError(f"Unsupported external asset reference in studio HTML: {rel_path}")
    abs_path = os.path.abspath(os.path.join(STUDIO_DIR, rel_path))
    studio_root = os.path.abspath(STUDIO_DIR)
    if os.path.commonpath([studio_root, abs_path]) != studio_root:
        raise ValueError(f"Asset path escapes studio directory: {rel_path}")
    if not os.path.isfile(abs_path):
        raise FileNotFoundError(f"Studio asset not found: {abs_path}")
    return abs_path


def inline_local_assets(html):
    inlined_files = []

    link_re = re.compile(
        r"""<link\b[^>]*rel\s*=\s*["']stylesheet["'][^>]*href\s*=\s*["']([^"']+)["'][^>]*/?>"""
        r"""|<link\b[^>]*href\s*=\s*["']([^"']+)["'][^>]*rel\s*=\s*["']stylesheet["'][^>]*/?>""",
        flags=re.IGNORECASE,
    )

    def repl_link(m):
        href = m.group(1) or m.group(2)
        css_path = _resolve_studio_asset(href)
        with open(css_path, "r", encoding="utf-8") as cf:
            css_text = cf.read()
        inlined_files.append(href)
        return "<style>\n" + css_text + "\n</style>"

    work = link_re.sub(repl_link, html)

    script_single_re = re.compile(
        r"""<script\b[^>]*\bsrc\s*=\s*["']([^"']+)["'][^>]*>\s*</script>""",
        flags=re.IGNORECASE,
    )
    script_group_re = re.compile(
        r"""(?:<script\b[^>]*\bsrc\s*=\s*["'][^"']+["'][^>]*>\s*</script>\s*)+""",
        flags=re.IGNORECASE,
    )

    def repl_script_group(m):
        parts = []
        for sm in script_single_re.finditer(m.group(0)):
            src = sm.group(1)
            js_path = _resolve_studio_asset(src)
            with open(js_path, "r", encoding="utf-8") as jf:
                parts.append(jf.read())
            inlined_files.append(src)
        return "<script>\n" + "\n".join(parts) + "\n</script>\n"

    work = script_group_re.sub(repl_script_group, work)
    return work, inlined_files


def minify_css(css):
    css = re.sub(r"/\*[\s\S]*?\*/", "", css)
    css = re.sub(r"\s+", " ", css).strip()
    css = re.sub(r"\s*([{}:;,>])\s*", r"\1", css)
    return css.replace(";}", "}")


def minify_js(js):
    """ASI-safe, string/template/regex-aware JS minifier (no external deps)."""
    out = []
    n = len(js)
    i = 0
    prev_sig = ""
    prev_word = ""
    regex_prev_words = {
        "return", "case", "throw", "in", "of", "typeof", "void",
        "delete", "do", "else", "new", "yield", "await",
    }
    regex_prev_chars = set("([{:;,=!?&|+-*%^~<>\n")

    def append_ws(ch):
        if not out:
            return
        if ch == "\n":
            while out and out[-1] in (" ", "\t"):
                out.pop()
            if out and out[-1] != "\n":
                out.append("\n")
        elif out[-1] not in (" ", "\t", "\n"):
            out.append(" ")

    def trim_space_before():
        while out and out[-1] in (" ", "\t"):
            out.pop()

    while i < n:
        ch = js[i]
        if ch in ("'", '"'):
            q = ch
            j = i + 1
            while j < n:
                if js[j] == "\\":
                    j += 2
                    continue
                if js[j] == q:
                    j += 1
                    break
                j += 1
            out.append(js[i:j])
            prev_sig = q
            prev_word = ""
            i = j
            continue

        if ch == "`":
            j = i + 1
            depth = 0
            while j < n:
                c2 = js[j]
                if c2 == "\\":
                    j += 2
                    continue
                if c2 == "$" and j + 1 < n and js[j + 1] == "{":
                    depth += 1
                    j += 2
                    continue
                if depth > 0:
                    if c2 == "{":
                        depth += 1
                    elif c2 == "}":
                        depth -= 1
                    j += 1
                    continue
                if c2 == "`":
                    j += 1
                    break
                j += 1
            out.append(js[i:j])
            prev_sig = "`"
            prev_word = ""
            i = j
            continue

        if ch == "/" and i + 1 < n and js[i + 1] == "/":
            j = i + 2
            while j < n and js[j] != "\n":
                j += 1
            if j < n:
                append_ws("\n")
                i = j + 1
            else:
                i = j
            continue

        if ch == "/" and i + 1 < n and js[i + 1] == "*":
            end = js.find("*/", i + 2)
            if end < 0:
                break
            append_ws("\n" if "\n" in js[i + 2:end] else " ")
            i = end + 2
            continue

        if ch == "/" and (prev_sig == "" or prev_sig in regex_prev_chars or prev_word in regex_prev_words):
            j = i + 1
            in_cls = False
            while j < n:
                c2 = js[j]
                if c2 == "\\":
                    j += 2
                    continue
                if c2 == "[":
                    in_cls = True
                elif c2 == "]":
                    in_cls = False
                elif c2 == "/" and not in_cls:
                    j += 1
                    while j < n and js[j].isalpha():
                        j += 1
                    break
                j += 1
            out.append(js[i:j])
            prev_sig = "/"
            prev_word = ""
            i = j
            continue

        if ch in (" ", "\t", "\r", "\n"):
            has_nl = ch == "\n"
            j = i + 1
            while j < n and js[j] in (" ", "\t", "\r", "\n"):
                if js[j] == "\n":
                    has_nl = True
                j += 1
            append_ws("\n" if has_nl else " ")
            i = j
            continue

        if ch.isalpha() or ch in ("_", "$"):
            j = i + 1
            while j < n and (js[j].isalnum() or js[j] in ("_", "$")):
                j += 1
            word = js[i:j]
            out.append(word)
            prev_sig = word[-1]
            prev_word = word
            i = j
            continue

        if ch in ("{", "}", "(", ")", "[", "]", ";", ",", "=", "?", ":", "<", ">", "*", "&", "|", "!"):
            if ch == "!" and prev_word:
                out.append(ch)
                j = i + 1
                while j < n and js[j] in (" ", "\t"):
                    j += 1
                prev_sig = ch
                prev_word = ""
                i = j
                continue
            trim_space_before()
            j = i + 1
            while j < n and js[j] in ("=", ">", "&", "|"):
                j += 1
            tok = js[i:j]
            out.append(tok)
            while j < n and js[j] in (" ", "\t"):
                j += 1
            prev_sig = tok[-1]
            prev_word = ""
            i = j
            continue

        out.append(ch)
        prev_sig = ch
        prev_word = ""
        i += 1

    lines = [ln.strip() for ln in "".join(out).split("\n")]
    return "\n".join(ln for ln in lines if ln)


def minify_html(html):
    styles = []
    scripts = []

    def repl_style(m):
        idx = len(styles)
        styles.append("<style>" + minify_css(m.group(1)) + "</style>")
        return f"\x00STYLE{idx}\x00"

    def repl_script(m):
        idx = len(scripts)
        scripts.append("<script>" + minify_js(m.group(1)) + "</script>")
        return f"\x00SCRIPT{idx}\x00"

    work = re.sub(r"<style>([\s\S]*?)</style>", repl_style, html, flags=re.IGNORECASE)
    work = re.sub(r"<script>([\s\S]*?)</script>", repl_script, work, flags=re.IGNORECASE)
    work = re.sub(r"<!--[\s\S]*?-->", "", work)
    work = re.sub(r">[ \t]*\r?\n[ \t]*<", "><", work)
    work = re.sub(r"\r?\n[ \t]+", " ", work)
    work = re.sub(r"[ \t]{2,}", " ", work)
    work = work.strip()

    for idx, s in enumerate(styles):
        work = work.replace(f"\x00STYLE{idx}\x00", s)
    for idx, s in enumerate(scripts):
        work = work.replace(f"\x00SCRIPT{idx}\x00", s)
    return work


def main():
    with open(HTML_PATH, "r", encoding="utf-8") as f:
        src_html = f.read()

    inlined_html, inlined_files = inline_local_assets(src_html)
    min_html = minify_html(inlined_html)
    min_bytes = min_html.encode("utf-8")

    co = zlib.compressobj(level=9, method=zlib.DEFLATED, wbits=-15)
    comp_bytes = co.compress(min_bytes) + co.flush()
    assert zlib.decompress(comp_bytes, -15) == min_bytes, "Deflate round-trip mismatch!"

    rows = []
    per_line = 32
    for off in range(0, len(comp_bytes), per_line):
        chunk = comp_bytes[off:off + per_line]
        rows.append("                " + ",".join(str(b) for b in chunk) + ",")

    lines = [
        "// <auto-generated by arena-card-diy/embed_studio.py — do not edit manually />",
        "#if YX_GAME",
        "using System;",
        "using CardDiy.Core;",
        "",
        "namespace ArenaCardDiy.Game",
        "{",
        "    public static class WorkbenchHtmlAsset",
        "    {",
        "        static byte[] s_cachedBytes;",
        "",
        "        public static byte[] GetHtmlBytes()",
        "        {",
        "            if (s_cachedBytes != null) return s_cachedBytes;",
        "            byte[] compressed = new byte[]",
        "            {",
    ]
    lines.extend(rows)
    lines.extend([
        "            };",
        "            byte[] raw;",
        "            string err;",
        "            if (!ManagedInflate.DecompressRaw(compressed, 0, compressed.Length, out raw, out err) || raw == null)",
        "                throw new InvalidOperationException(\"解包工作台前端失败：\" + (err ?? \"unknown\"));",
        "            s_cachedBytes = raw;",
        "            return s_cachedBytes;",
        "        }",
        "    }",
        "}",
        "#endif",
        "",
    ])

    os.makedirs(os.path.dirname(OUT_PATH), exist_ok=True)
    with open(OUT_PATH, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))

    assets_note = ", ".join(inlined_files) if inlined_files else "none"
    print(
        f"Embedded {HTML_PATH} (inlined: {assets_note}): "
        f"bundled={len(inlined_html.encode('utf-8'))}B -> min={len(min_bytes)}B -> deflate9={len(comp_bytes)}B -> {OUT_PATH}"
    )


if __name__ == "__main__":
    main()
