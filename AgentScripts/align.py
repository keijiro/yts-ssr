# Forced alignment of caption segments against the narration clips.
# Synthesizes each segment with macOS `say` (Kyoko), then aligns the
# synthesized reference to the narration with MFCC + DTW and prints the
# boundary times (seconds from the start of each clip).
#
# Usage: python3 AgentScripts/align.py References/narration
# Edit SEGS when captions or narration change. Segments are spoken text
# (write "Unity" as "ユニティ" etc.); boundaries are printed between them.
import subprocess, wave, sys, os, tempfile, numpy as np
from scipy.signal import stft
from scipy.fft import dct

SR = 24000
HOP = 0.01
OUT = tempfile.mkdtemp(prefix='align_')
NARR = sys.argv[1]

SEGS = {
 '01': ["反射表現は", "ゲームグラフィックスにおける", "最大のテーマのひとつです"],
 '02': ["古典的なアプローチとしては", "反転したオブジェクトを配置する", "というものがあります"],
 '03': ["これは特に", "ツーディーゲームでは", "今でも有力な手法ですね"],
 '04': ["スリーディーグラフィックスの場合", "現在よく使われる", "手法のひとつが", "スクリーンスペースリフレクション", "略して", "エスエスアールです"],
 '05': ["エスエスアールは", "ものすごく大雑把に言うと", "画面上の情報を利用して", "反射をシミュレートする手法です"],
 '06': ["既に画面にある情報を", "再利用することで", "比較的正確な反射を", "そこそこのコストで実現できる", "というのが特徴です"],
 '07': ["ユニティでは", "ユニティ6.7から", "ユーアールピーでも", "エスエスアールがサポートされました"],
 '08': ["エスエスアールは", "ハマれば理想的なソリューションですが", "近似的な処理であるがゆえの", "制約も多いです"],
 '09': ["画面上の情報を利用するので", "画面からハミ出たオブジェクトは", "反射できません"],
 '10': ["また", "オブジェクトの隠れた部分や", "裏側の情報も", "再現できませんね"],
 '11': ["これらの弱点を", "うまく隠すことができれば", "強力なエフェクトです"],
 '12': ["ぜひ", "効果的に利用して下さい"],
}

def read(path):
    w = wave.open(path); n = w.getnframes()
    x = np.frombuffer(w.readframes(n), dtype=np.int16).astype(np.float32) / 32768
    assert w.getframerate() == SR, w.getframerate()
    return x

def trim(x, th=0.01):
    idx = np.where(np.abs(x) > th)[0]
    return x[idx[0]:idx[-1]+1] if len(idx) else x

def mel_fb(nfft, nmel=40):
    def hz2mel(h): return 2595*np.log10(1+h/700)
    def mel2hz(m): return 700*(10**(m/2595)-1)
    mels = np.linspace(hz2mel(80), hz2mel(7600), nmel+2)
    bins = np.floor((nfft+1)*mel2hz(mels)/SR).astype(int)
    fb = np.zeros((nmel, nfft//2+1))
    for i in range(nmel):
        a, b, c = bins[i], bins[i+1], bins[i+2]
        for k in range(a, b): fb[i, k] = (k-a)/max(b-a,1)
        for k in range(b, c): fb[i, k] = (c-k)/max(c-b,1)
    return fb

FB = mel_fb(1024)
def mfcc(x):
    _, _, Z = stft(x, fs=SR, nperseg=int(SR*0.025), noverlap=int(SR*0.025)-int(SR*HOP), nfft=1024, boundary=None, padded=False)
    P = np.abs(Z)**2
    M = np.log(FB @ P + 1e-8)
    C = dct(M, axis=0, norm='ortho')[1:14]
    C = (C - C.mean(axis=1, keepdims=True)) / (C.std(axis=1, keepdims=True) + 1e-6)
    d = np.gradient(C, axis=1)
    return np.vstack([C, d*2]).T

def dtw(A, B):
    An = A / np.linalg.norm(A, axis=1, keepdims=True)
    Bn = B / np.linalg.norm(B, axis=1, keepdims=True)
    D = 1 - An @ Bn.T
    n, m = D.shape
    C = np.full((n+1, m+1), np.inf); C[0,0] = 0
    for i in range(1, n+1):
        Ci, Cp, Di = C[i], C[i-1], D[i-1]
        for j in range(1, m+1):
            Ci[j] = Di[j-1] + min(Cp[j-1], Cp[j], Ci[j-1])
    i, j = n, m; path = []
    while i > 0 and j > 0:
        path.append((i-1, j-1))
        k = np.argmin([C[i-1,j-1], C[i-1,j], C[i,j-1]])
        if k == 0: i, j = i-1, j-1
        elif k == 1: i -= 1
        else: j -= 1
    return path[::-1]

for key, segs in SEGS.items():
    parts, bounds, t = [], [], 0.0
    gap = np.zeros(int(SR*0.08), np.float32)
    for k, s in enumerate(segs):
        p = f'{OUT}/ref_{key}_{k}.wav'
        subprocess.run(['say', '-v', 'Kyoko', '-r', '230', '-o', p, '--file-format=WAVE', '--data-format=LEI16@24000', s], check=True)
        y = trim(read(p))
        parts += [y, gap]; t += len(y)/SR; bounds.append(t); t += len(gap)/SR
    ref = np.concatenate(parts)
    nar_full = read(f'{NARR}/{key}.wav')
    idx = np.where(np.abs(nar_full) > 0.01)[0]; off = idx[0]/SR
    nar = nar_full[idx[0]:idx[-1]+1]
    A, B = mfcc(ref), mfcc(nar)
    path = dtw(A, B)
    mp = {}
    for i, j in path: mp.setdefault(i, []).append(j)
    res = []
    for b in bounds[:-1]:
        i = min(int(round(b/HOP)), len(A)-1)
        j = np.median(mp[i]); res.append(round(off + j*HOP, 2))
    print(key, f'start={off:.2f} end={off+len(nar)/SR:.2f}', 'bounds:', [float(b) for b in res])
