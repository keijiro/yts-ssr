# Forced alignment of caption segments against the narration clips.
# Synthesizes each segment with macOS `say` (Yuna), then aligns the
# synthesized reference to the narration with MFCC + DTW and prints the
# boundary times (seconds from the start of each clip).
#
# Usage: python3 AgentScripts/align.py References/narration
# Edit SEGS when captions or narration change. Segments are spoken text
# (write "Unity" as "유니티" and numbers in words); boundaries are printed
# between them.
import subprocess, wave, sys, os, tempfile, numpy as np
from scipy.signal import stft
from scipy.fft import dct

SR = 24000
VOICE = 'Yuna'  # macOS Korean voice (the Japanese version used Kyoko)
RATE = sys.argv[2] if len(sys.argv) > 2 else '230'
HOP = 0.01
OUT = tempfile.mkdtemp(prefix='align_')
NARR = sys.argv[1]

SEGS = {
 '01': ["반사 표현은", "게임 그래픽스에서", "가장 큰 테마 중 하나입니다"],
 '02': ["고전적인 접근 방식으로는", "반전된 오브젝트를", "배치하는 방법이 있습니다"],
 '03': ["이것은 특히", "투디 게임에서는", "지금도 유력한 기법이죠"],
 '04': ["쓰리디 그래픽스의 경우", "현재 자주 쓰이는", "기법 중 하나가", "스크린 스페이스 리플렉션", "줄여서", "에스에스알입니다"],
 '05': ["에스에스알은", "아주 대략적으로 말하면", "화면상의 정보를 이용해", "반사를 시뮬레이션하는 기법입니다"],
 '06': ["이미 화면에 있는 정보를", "재활용함으로써", "비교적 정확한 반사를", "적당한 비용으로 구현할 수 있다는", "것이 특징입니다"],
 '07': ["유니티에서는", "유니티 육 점 칠부터", "유알피에서도", "에스에스알이 지원됩니다"],
 '08': ["에스에스알은", "잘 맞아떨어지면 이상적인 솔루션이지만", "근사적인 처리이기 때문에", "제약도 많습니다"],
 '09': ["화면상의 정보를 이용하기 때문에", "화면 밖으로 벗어난 오브젝트는", "반사할 수 없습니다"],
 '10': ["또한", "오브젝트의 가려진 부분이나", "뒷면의 정보도", "재현할 수 없죠"],
 '11': ["이러한 약점을", "잘 감출 수 있다면", "강력한 이펙트입니다"],
 '12': ["꼭", "효과적으로 활용해 보세요"],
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
        subprocess.run(['say', '-v', VOICE, '-r', RATE, '-o', p, '--file-format=WAVE', '--data-format=LEI16@24000', s], check=True)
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
