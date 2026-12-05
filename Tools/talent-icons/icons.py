# Talent icons: white glyphs on transparent, 100x100 viewBox. Rendered to 128px PNGs.
S='stroke="#fff" stroke-linecap="round" stroke-linejoin="round" fill="none"'
F='fill="#fff"'
def arrow(x1,y1,x2,y2,w=6,head=12):
    import math
    a=math.atan2(y2-y1,x2-x1); hx,hy=x2,y2
    l=(x2-head*math.cos(a)+head*0.6*math.sin(a), y2-head*math.sin(a)-head*0.6*math.cos(a))
    r=(x2-head*math.cos(a)-head*0.6*math.sin(a), y2-head*math.sin(a)+head*0.6*math.cos(a))
    fx,fy=x1,y1
    f1=(fx+8*math.cos(a)+6*math.sin(a), fy+8*math.sin(a)-6*math.cos(a))
    f2=(fx+8*math.cos(a)-6*math.sin(a), fy+8*math.sin(a)+6*math.cos(a))
    return (f'<line x1="{x1}" y1="{y1}" x2="{x2-6*math.cos(a):.1f}" y2="{y2-6*math.sin(a):.1f}" {S} stroke-width="{w}"/>'
            f'<polygon points="{hx},{hy} {l[0]:.1f},{l[1]:.1f} {r[0]:.1f},{r[1]:.1f}" {F}/>'
            f'<polyline points="{f1[0]:.1f},{f1[1]:.1f} {x1},{y1} {f2[0]:.1f},{f2[1]:.1f}" {S} stroke-width="4"/>')
def paw(cx,cy,s=1):
    return (f'<g transform="translate({cx},{cy}) scale({s})">'
            f'<ellipse cx="0" cy="10" rx="14" ry="12" {F}/>'
            f'<ellipse cx="-17" cy="-6" rx="6" ry="8" {F}/><ellipse cx="17" cy="-6" rx="6" ry="8" {F}/>'
            f'<ellipse cx="-7" cy="-18" rx="6" ry="8" {F}/><ellipse cx="7" cy="-18" rx="6" ry="8" {F}/></g>')
def skull(cx,cy,s=1):
    return (f'<g transform="translate({cx},{cy}) scale({s})">'
            f'<path d="M-22,2 C-22,-26 22,-26 22,2 L22,8 L12,12 L12,22 L-12,22 L-12,12 L-22,8 Z" {F}/>'
            f'<circle cx="-9" cy="-1" r="6" fill="#000"/><circle cx="9" cy="-1" r="6" fill="#000"/>'
            f'<polygon points="0,6 -4,13 4,13" fill="#000"/>'
            f'<line x1="-5" y1="15" x2="-5" y2="22" stroke="#000" stroke-width="3"/><line x1="5" y1="15" x2="5" y2="22" stroke="#000" stroke-width="3"/></g>')
def sword(x1,y1,x2,y2):
    import math
    a=math.atan2(y2-y1,x2-x1); px,py=-math.sin(a),math.cos(a)
    g1=(x1+18*math.cos(a)+12*px,y1+18*math.sin(a)+12*py); g2=(x1+18*math.cos(a)-12*px,y1+18*math.sin(a)-12*py)
    return (f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" {S} stroke-width="8"/>'
            f'<line x1="{g1[0]:.1f}" y1="{g1[1]:.1f}" x2="{g2[0]:.1f}" y2="{g2[1]:.1f}" {S} stroke-width="7"/>'
            f'<circle cx="{x1}" cy="{y1}" r="5" {F}/>')
def dagger(): return ('<path d="M50,8 L60,22 L58,62 L42,62 L40,22 Z" fill="#fff"/>'
    f'<line x1="28" y1="64" x2="72" y2="64" {S} stroke-width="7"/><line x1="50" y1="66" x2="50" y2="86" {S} stroke-width="8"/><circle cx="50" cy="90" r="5" {F}/>')
def drop(cx,cy,s=1): return f'<path transform="translate({cx},{cy}) scale({s})" d="M0,-30 C10,-14 22,0 22,12 A22,22 0 0 1 -22,12 C-22,0 -10,-14 0,-30 Z" {F}/>'
def flame(cx,cy,s=1): return (f'<path transform="translate({cx},{cy}) scale({s})" d="M0,-38 C8,-22 26,-12 24,8 C22,26 10,34 0,34 C-14,34 -26,24 -24,6 C-22,-6 -14,-10 -12,-20 C-6,-12 -4,-6 -2,-4 C2,-16 0,-28 0,-38 Z" {F}/>'
    f'<path transform="translate({cx},{cy}) scale({s})" d="M0,4 C6,12 10,18 8,24 C6,30 -6,30 -8,24 C-10,18 -4,14 0,4 Z" fill="#000"/>')
def heart(cx,cy,s=1): return f'<path transform="translate({cx},{cy}) scale({s})" d="M0,28 C-30,8 -34,-10 -24,-20 C-16,-28 -4,-24 0,-14 C4,-24 16,-28 24,-20 C34,-10 30,8 0,28 Z" {F}/>'
def shield(cx,cy,r=36):
    return (f'<circle cx="{cx}" cy="{cy}" r="{r}" {S} stroke-width="7"/>'
            f'<line x1="{cx-r+8}" y1="{cy}" x2="{cx+r-8}" y2="{cy}" {S} stroke-width="3"/><line x1="{cx}" y1="{cy-r+8}" x2="{cx}" y2="{cy+r-8}" {S} stroke-width="3"/>'
            f'<circle cx="{cx}" cy="{cy}" r="11" {F}/>')
def star(cx,cy,r,ri,n=5,rot=-90):
    import math
    pts=[]
    for i in range(2*n):
        rr=r if i%2==0 else ri; a=math.radians(rot+i*180/n); pts.append(f'{cx+rr*math.cos(a):.1f},{cy+rr*math.sin(a):.1f}')
    return f'<polygon points="{" ".join(pts)}" {F}/>'
def bolt(): return '<polygon points="58,6 24,54 46,54 36,94 76,40 54,40 66,6" fill="#fff"/>'

I={}
# ---- side (class bonus) icons ----
I['H-A']=f'<circle cx="50" cy="50" r="38" {S} stroke-width="7"/><circle cx="50" cy="50" r="22" {S} stroke-width="7"/><circle cx="50" cy="50" r="7" {F}/>'
I['H-B']=f'<g transform="rotate(-35 50 50)"><rect x="28" y="43" width="44" height="14" {F}/><circle cx="25" cy="41" r="10" {F}/><circle cx="25" cy="59" r="10" {F}/><circle cx="75" cy="41" r="10" {F}/><circle cx="75" cy="59" r="10" {F}/></g>'
I['W-A']=sword(20,80,82,18)+sword(80,80,18,18)
I['W-B']=shield(50,50)
I['M-A']=flame(50,54,1.15)
I['M-B']=drop(50,58,1.35)
I['R-A']=dagger()
I['R-B']=(f'<path d="M18,20 Q46,46 82,82" {S} stroke-width="9"/><path d="M82,18 Q54,46 18,82" {S} stroke-width="9"/>'
          f'<path d="M24,14 Q50,40 88,76" {S} stroke-width="3"/><path d="M88,24 Q60,50 24,88" {S} stroke-width="3"/>')
# ---- roots ----
I['H-R']=paw(50,54,1.5)
I['W-R']=(f'<path d="M14,60 C14,18 86,18 86,60 Z" {F}/><rect x="10" y="56" width="80" height="10" rx="3" {F}/>'
          f'<rect x="45" y="60" width="10" height="30" rx="3" {F}/><path d="M16,66 L16,84 L32,78 L32,66 Z" {F}/><path d="M84,66 L84,84 L68,78 L68,66 Z" {F}/>'
          f'<path d="M50,22 L50,56" stroke="#000" stroke-width="4"/>')
I['M-R']=(f'<path d="M30,10 L70,10 L80,50 L70,90 L30,90 L20,50 Z" {S} stroke-width="6"/>'
          f'<path d="M42,26 L42,76 M42,30 L60,42 M42,46 L60,58" {S} stroke-width="7"/>')
I['R-R']=(f'<path d="M34,10 L56,10 L56,58 L84,70 C92,74 90,90 80,90 L30,90 Z" {F}/>'
          f'<path d="M34,28 C18,18 8,22 4,30 C14,30 22,34 34,40 Z" {F}/><path d="M34,44 C20,38 10,42 6,50 C16,50 24,52 34,56 Z" {F}/>')
# ---- Hunter majors ----
I['H-AM1']=(f'<circle cx="50" cy="50" r="30" {S} stroke-width="6"/><path d="M50,8 L50,30 M50,70 L50,92 M8,50 L30,50 M70,50 L92,50" {S} stroke-width="7"/><circle cx="50" cy="50" r="6" {F}/>')
I['H-AM2']=arrow(50,90,50,12)+arrow(44,90,18,22)+arrow(56,90,82,22)
I['H-AM3']=(f'<path d="M6,50 Q50,8 94,50 Q50,92 6,50 Z" {S} stroke-width="6"/><circle cx="50" cy="50" r="15" {F}/>'
            f'<path d="M50,30 L50,70 M30,50 L70,50" stroke="#000" stroke-width="4"/>')
I['H-AM4']=(f'<path d="M22,34 C10,34 10,16 24,16 C26,6 44,4 48,14 C56,6 74,8 74,20 C88,20 88,34 76,34 Z" {F}/>'
            +arrow(30,42,24,92,5,10)+arrow(52,42,48,94,5,10)+arrow(74,42,70,92,5,10))
I['H-BM1']=(f'<path d="M10,72 C24,70 52,60 70,36 L74,14 L94,30 L84,44 C66,74 36,86 12,86 Z" {F}/>'
            f'<path d="M30,72 L34,82 M48,64 L54,74 M64,50 L72,58" stroke="#000" stroke-width="4" stroke-linecap="round"/>')
I['H-BM2']=paw(50,62,1.2)+'<polygon points="22,30 30,8 42,22 50,4 58,22 70,8 78,30" fill="#fff"/>'
I['H-BM3']=paw(34,58,0.95)+sword(60,88,90,14).replace('stroke-width="8"','stroke-width="6"')
I['H-BM4']=paw(28,40,0.95)+paw(70,64,0.95)
# ---- Warrior majors ----
I['W-AM1']=(f'<path d="M18,40 L50,14 L82,40" {S} stroke-width="9"/><path d="M18,64 L50,38 L82,64" {S} stroke-width="9"/><path d="M18,88 L50,62 L82,88" {S} stroke-width="9"/>')
I['W-AM2']=(f'<line x1="30" y1="94" x2="62" y2="10" {S} stroke-width="8"/>'
            f'<path d="M58,12 C82,14 94,36 86,60 C78,50 66,46 50,46 Z" {F}/>')
I['W-AM3']=(f'<path d="M12,54 L40,40 L40,68 Z" {F}/><path d="M38,42 C48,30 62,30 64,54 C62,78 48,78 38,66 Z" {F}/>'
            f'<path d="M72,36 Q82,54 72,72 M82,26 Q96,54 82,82" {S} stroke-width="6"/>')
I['W-AM4']=(f'<rect x="26" y="6" width="48" height="26" rx="4" {F}/><line x1="50" y1="30" x2="50" y2="58" {S} stroke-width="9"/>'
            f'<path d="M6,78 Q50,54 94,78" {S} stroke-width="7"/><path d="M18,92 Q50,74 82,92" {S} stroke-width="6"/>')
I['W-BM1']=shield(42,56,30)+(f'<path d="M66,14 C90,20 94,46 80,58" {S} stroke-width="6"/><polygon points="72,62 86,50 90,68" {F}/>')
I['W-BM2']=(f'<path d="M6,88 L38,24 L52,46 L64,32 L94,88 Z" {F}/><path d="M32,36 L38,24 L46,36 Z" fill="#000"/><path d="M60,40 L64,32 L70,42 Z" fill="#000"/>')
I['W-BM3']=(f'<line x1="26" y1="8" x2="26" y2="94" {S} stroke-width="7"/><path d="M30,12 L84,12 L70,32 L84,52 L30,52 Z" {F}/>'
            f'<circle cx="50" cy="32" r="8" fill="#000"/>')
I['W-BM4']=(f'<path d="M50,6 L86,18 L84,52 C80,74 64,88 50,94 C36,88 20,74 16,52 L14,18 Z" {S} stroke-width="6"/>'+heart(50,50,0.9))
# ---- Mage majors ----
I['M-AM1']=star(50,50,42,10,4,-90)+star(78,22,14,4,4,-90)
I['M-AM2']=(f'<polygon points="50,10 86,72 14,72" {S} stroke-width="6"/><polygon points="50,90 14,28 86,28" {S} stroke-width="6"/><circle cx="50" cy="50" r="9" {F}/>')
I['M-AM3']=(f'<circle cx="50" cy="50" r="20" {F}/>'+''.join(
    f'<line x1="{50+28*__import__("math").cos(a):.1f}" y1="{50+28*__import__("math").sin(a):.1f}" x2="{50+44*__import__("math").cos(a):.1f}" y2="{50+44*__import__("math").sin(a):.1f}" {S} stroke-width="6"/>'
    for a in [i*3.14159/4 for i in range(8)]))
I['M-AM4']=bolt()
I['M-BM1']=skull(42,54,1.3)+f'<path d="M80,10 L80,34 M68,22 L92,22" {S} stroke-width="7"/>'
I['M-BM2']=star(50,50,46,24,8,-90)+'<circle cx="50" cy="50" r="12" fill="#000"/>'
I['M-BM3']=(f'<line x1="22" y1="94" x2="62" y2="8" {S} stroke-width="7"/>'
            f'<path d="M60,10 C88,14 96,40 86,62 C80,42 70,32 52,28 Z" {F}/>')
I['M-BM4']=(f'<path d="M12,76 L8,26 L30,46 L50,14 L70,46 L92,26 L88,76 Z" {F}/><rect x="12" y="80" width="76" height="10" {F}/>'
            f'<circle cx="50" cy="56" r="7" fill="#000"/>')
# ---- Rogue majors ----
I['R-AM1']=(f'<path d="M50,8 C24,8 14,32 14,52 L14,92 L86,92 L86,52 C86,32 76,8 50,8 Z" {F}/>'
            f'<path d="M50,30 C34,30 28,44 28,58 L28,80 L72,80 L72,58 C72,44 66,30 50,30 Z" fill="#000"/>'
            f'<path d="M36,56 L46,60 M64,56 L54,60" stroke="#fff" stroke-width="4" stroke-linecap="round"/>')
I['R-AM2']=(f'<path d="M66,10 A40,40 0 1 0 90,62 A32,32 0 1 1 66,10 Z" {F}/>'
            f'<path d="M4,40 L22,40 M8,54 L20,54 M4,68 L18,68" {S} stroke-width="4"/>')
I['R-AM3']=(f'<circle cx="50" cy="50" r="38" {S} stroke-width="7"/><path d="M28,28 L72,72 M72,28 L28,72" {S} stroke-width="9"/>')
I['R-AM4']=heart(50,58,1.25)+'<g transform="rotate(35 50 50)"><path d="M50,0 L56,10 L55,44 L45,44 L44,10 Z" fill="#fff" stroke="#000" stroke-width="3"/><line x1="36" y1="45" x2="64" y2="45" stroke="#000" stroke-width="5"/></g>'
I['R-BM1']=(f'<path d="M8,36 L60,36 C76,36 78,14 64,14 C54,14 52,26 58,28" {S} stroke-width="7"/>'
            f'<path d="M8,56 L74,56 C92,56 92,82 76,82 C66,82 64,72 70,68" {S} stroke-width="7"/><path d="M8,74 L44,74" {S} stroke-width="7"/>')
I['R-BM2']=(f'<path d="M82,8 C40,14 18,46 20,86 C44,80 76,58 82,8 Z" {F}/><path d="M80,12 L12,94" stroke="#000" stroke-width="4" stroke-linecap="round"/>'
            f'<path d="M12,94 L28,74" {S} stroke-width="4"/>')
I['R-BM3']=star(50,52,44,18,5)
I['R-BM4']=''.join(f'<path d="M{16+i*15},{86-i*4} L{32+i*15},{14+i*2}" {S} stroke-width="5"/>' for i in range(5))+f'<path d="M10,60 L90,40" {S} stroke-width="5"/>'

import os,subprocess
os.makedirs('png',exist_ok=True); os.makedirs('svg',exist_ok=True)
for k,v in I.items():
    svg=f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="128" height="128">{v}</svg>'
    open(f'svg/{k}.svg','w').write(svg)
    subprocess.run(['rsvg-convert','-w','128','-h','128',f'svg/{k}.svg','-o',f'png/{k}.png'],check=True)
print(len(I))
