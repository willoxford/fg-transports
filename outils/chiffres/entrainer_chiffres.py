# Entraîne le petit réseau de lecture des chiffres manuscrits (palettes Europe sur les CMR).
# Classes 0-9 = chiffres, 10 = « pas un chiffre » (rature, tiret, barre, gribouillis…).
# La normalisation (Normaliser) est reproduite à l'identique en C# (LecteurChiffres.Normaliser).
import gzip, struct, sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

RACINE = sys.argv[1]          # dossier des fichiers MNIST
POLICES = sys.argv[2]         # dossier des polices Liberation
SORTIE = sys.argv[3]          # fichier des poids
rng = np.random.default_rng(42); random.seed(42)

def lire_images(nom):
    with gzip.open(os.path.join(RACINE, nom)) as f:
        _, n, h, w = struct.unpack('>IIII', f.read(16))
        return np.frombuffer(f.read(), np.uint8).reshape(n, h, w)
def lire_etiquettes(nom):
    with gzip.open(os.path.join(RACINE, nom)) as f:
        f.read(8); return np.frombuffer(f.read(), np.uint8)

def Normaliser(encre):
    """encre : tableau float (0 = blanc, 1 = encre). Recadre, ramène le grand côté à 20 px, centre par le barycentre dans 28×28."""
    ys, xs = np.nonzero(encre > 0.1)
    if len(ys) == 0: return np.zeros((28, 28), np.float32)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    c = encre[y0:y1, x0:x1]
    h, w = c.shape
    e = 20.0 / max(h, w)
    nh, nw = max(1, int(round(h * e))), max(1, int(round(w * e)))
    r = Redimensionner(c, nh, nw)
    t = np.zeros((28, 28), np.float32)
    oy, ox = (28 - nh) // 2, (28 - nw) // 2
    t[oy:oy + nh, ox:ox + nw] = r
    s = t.sum()
    if s > 0:
        yy, xx = np.mgrid[0:28, 0:28]
        cy, cx = (yy * t).sum() / s, (xx * t).sum() / s
        dy, dx = int(round(13.5 - cy)), int(round(13.5 - cx))
        t = Decaler(t, dy, dx)
    return np.clip(t, 0, 1)

def Redimensionner(c, nh, nw):
    """Moyenne des pixels source dont le centre tombe dans la case cible ; plus proche voisin s'il n'y en a aucun."""
    h, w = c.shape
    r = np.zeros((nh, nw), np.float32)
    for i in range(nh):
        sy0, sy1 = i * h / nh, (i + 1) * h / nh
        ya, yb = int(math.ceil(sy0 - 0.5)), int(math.ceil(sy1 - 0.5))
        for j in range(nw):
            sx0, sx1 = j * w / nw, (j + 1) * w / nw
            xa, xb = int(math.ceil(sx0 - 0.5)), int(math.ceil(sx1 - 0.5))
            if yb > ya and xb > xa: r[i, j] = c[ya:yb, xa:xb].mean()
            else: r[i, j] = c[min(h - 1, int((sy0 + sy1) / 2)), min(w - 1, int((sx0 + sx1) / 2))]
    return r

def Decaler(t, dy, dx):
    r = np.zeros_like(t)
    ys, yd = (slice(max(0, -dy), 28 - max(0, dy)), slice(max(0, dy), 28 - max(0, -dy)))
    xs, xd = (slice(max(0, -dx), 28 - max(0, dx)), slice(max(0, dx), 28 - max(0, -dx)))
    r[yd, xd] = t[ys, xs]
    return r

def Deformer(img28, epaisseur=True):
    """Variation d'écriture : grandit, tourne, penche, épaissit/amincit, flou de scan."""
    im = Image.fromarray(img28).resize((84, 84), Image.BILINEAR)
    im = im.rotate(random.uniform(-14, 14), resample=Image.BILINEAR)
    sh = random.uniform(-0.3, 0.3)
    im = im.transform(im.size, Image.AFFINE, (1, sh, -sh * 42, 0, random.uniform(0.85, 1.15), 0), resample=Image.BILINEAR)
    if epaisseur:
        k = random.choice([None, None, 'max3', 'max5', 'min3'])
        if k == 'max3': im = im.filter(ImageFilter.MaxFilter(3))
        elif k == 'max5': im = im.filter(ImageFilter.MaxFilter(5))
        elif k == 'min3': im = im.filter(ImageFilter.MinFilter(3))
    # petite résolution de scan (un chiffre de CMR fait ~25-40 px de haut à 200-300 dpi)
    taille = random.randint(22, 60)
    im = im.resize((taille, taille), Image.BILINEAR)
    if random.random() < 0.3: im = im.filter(ImageFilter.GaussianBlur(random.uniform(0.3, 0.9)))
    a = np.asarray(im, np.float32) / 255.0
    a = np.clip(a * random.uniform(0.7, 1.2), 0, 1)
    a[a < 0.12] = 0     # le fond d'un scan est mis à blanc par le seuil
    return Normaliser(a)

def Europeen(img28, chiffre):
    """Écriture française : « 1 » avec un crochet en haut (parfois un pied), « 7 » barré au milieu."""
    im = Image.fromarray(img28).resize((84, 84), Image.BILINEAR)
    a = np.asarray(im); ys, xs = np.nonzero(a > 100)
    if len(ys) == 0: return img28
    y0, y1 = ys.min(), ys.max(); h = y1 - y0
    d = ImageDraw.Draw(im); ep = random.randint(5, 9)
    if chiffre == 1:
        xt = xs[ys <= y0 + 3].mean()
        l = random.uniform(0.25, 0.5) * h; ang = math.radians(random.uniform(15, 55))
        d.line([(xt, y0 + 1), (xt - l * math.cos(ang), y0 + 1 + l * math.sin(ang))], fill=255, width=ep)
        if random.random() < 0.3:
            xb = xs[ys >= y1 - 3].mean(); lb = random.uniform(0.2, 0.35) * h
            d.line([(xb - lb, y1), (xb + lb, y1 + random.uniform(-3, 3))], fill=255, width=ep)
    else:
        ym = int(y0 + h * random.uniform(0.45, 0.6)); xm = xs[np.abs(ys - ym) <= 2].mean() if (np.abs(ys - ym) <= 2).any() else xs.mean()
        l = random.uniform(0.18, 0.3) * h; inc = random.uniform(-4, 4)
        d.line([(xm - l, ym + inc), (xm + l, ym - inc)], fill=255, width=ep)
    return np.asarray(im.resize((28, 28), Image.BILINEAR))

# Chiffres tracés au stylo, en plusieurs styles d'écriture (dont les styles français absents de MNIST : « 2 » en Z,
# « 4 » ouvert, « 1 » à crochet, « 7 » barré, « 0 » rond). Chaque style est une liste de traits ; un trait est une suite
# de points de contrôle (x de 0 à 0,7, y de 0 en haut à 1 en bas), lissée comme une courbe de Bézier.
STYLES = {
    0: [[[(0.35 + 0.35 * math.sin(2 * math.pi * k / 12), 0.5 - 0.5 * math.cos(2 * math.pi * k / 12)) for k in range(13)]],
        [[(0.35 + 0.37 * math.sin(2 * math.pi * k / 12 - 0.4), 0.5 - 0.5 * math.cos(2 * math.pi * k / 12 - 0.4)) for k in range(15)]]],
    1: [[[(0.35, 0), (0.35, 1)]],
        [[(0.1, 0.3), (0.35, 0), (0.35, 1)]],
        [[(0.05, 0.25), (0.4, 0), (0.38, 1)], [(0.15, 1), (0.6, 1)]]],
    2: [[[(0.05, 0.25), (0.15, -0.05), (0.7, -0.05), (0.6, 0.35), (0.05, 1), (0.7, 1)]],
        [[(0.0, 0.05), (0.65, 0.05), (0.05, 0.95), (0.7, 0.95)]],
        [[(0.05, 0.1), (0.6, 0.0), (0.05, 0.95), (0.3, 1.05), (0.7, 0.9)]],
        [[(0.05, 0.3), (0.3, -0.05), (0.7, 0.2), (0.1, 0.9), (0.0, 1.0), (0.2, 0.85), (0.7, 1.0)]]],
    3: [[[(0.05, 0.1), (0.6, -0.1), (0.6, 0.45), (0.2, 0.48)], [(0.2, 0.48), (0.75, 0.5), (0.7, 1.1), (0.05, 0.9)]],
        [[(0.05, 0.02), (0.65, 0.02), (0.25, 0.45), (0.75, 0.55), (0.65, 1.05), (0.05, 0.9)]]],
    4: [[[(0.5, 0), (0.0, 0.7), (0.7, 0.7)], [(0.5, 0.3), (0.5, 1)]],
        [[(0.1, 0), (0.05, 0.55), (0.6, 0.55)], [(0.55, 0.0), (0.55, 1.0)]],
        [[(0.1, 0.0), (0.05, 0.5), (0.35, 0.6), (0.6, 0.45), (0.6, 0.0)], [(0.6, 0.0), (0.58, 1.05)]],
        [[(0.15, 0.0), (0.05, 0.45), (0.65, 0.5), (0.65, 0.0), (0.6, 1.05)]]],
    5: [[[(0.6, 0), (0.12, 0), (0.08, 0.45)], [(0.08, 0.45), (0.6, 0.3), (0.75, 1.05), (0.05, 0.95)]],
        [[(0.1, 0.0), (0.08, 0.45), (0.55, 0.35), (0.7, 0.75), (0.4, 1.0), (0.05, 0.9)], [(0.1, 0.0), (0.65, 0.0)]]],
    6: [[[(0.55, 0), (0.0, 0.3), (0.0, 1.0), (0.35, 1.0), (0.65, 0.8), (0.55, 0.5), (0.15, 0.55), (0.05, 0.75)]],
        [[(0.65, 0.05), (0.2, 0.2), (0.0, 0.7), (0.3, 1.0), (0.65, 0.75), (0.4, 0.5), (0.05, 0.7)]]],
    7: [[[(0, 0), (0.7, 0), (0.25, 1)]],
        [[(0, 0), (0.7, 0), (0.25, 1)], [(0.2, 0.5), (0.65, 0.5)]],
        [[(0.0, 0.15), (0.05, 0.0), (0.7, 0.02), (0.3, 1.0)], [(0.25, 0.5), (0.65, 0.48)]]],
    8: [[[(0.35, 0.5), (0.0, 0.3), (0.35, 0), (0.7, 0.3), (0.35, 0.5), (0.0, 0.75), (0.35, 1), (0.7, 0.75), (0.35, 0.5)]]],
    9: [[[(0.65, 0.25), (0.35, 0), (0.0, 0.25), (0.35, 0.5), (0.65, 0.3)], [(0.65, 0.1), (0.6, 1.0)]],
        [[(0.65, 0.25), (0.35, 0), (0.0, 0.25), (0.35, 0.5), (0.65, 0.3), (0.6, 0.7), (0.3, 1.0)]]],
}

def Lisser(pts, n=24):
    """Courbe passant près des points de contrôle (Catmull-Rom)."""
    if len(pts) == 2: return [pts[0], pts[1]]
    p = [pts[0]] + pts + [pts[-1]]; r = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = p[i - 1], p[i], p[i + 1], p[i + 2]
        for k in range(n):
            t = k / n; t2 = t * t; t3 = t2 * t
            r.append(tuple(0.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t2
                                 + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t3) for j in range(2)))
    r.append(pts[-1]); return r

def AuStylo(ch):
    """Un chiffre écrit au stylo dans un des styles, chaque point tremblé, penché, épaissi au hasard."""
    style = random.choice(STYLES[ch]); bruit = random.uniform(0.015, 0.05)
    larg = random.uniform(0.75, 1.3); pente = random.uniform(-0.35, 0.25)
    im = Image.new('L', (96, 96), 0); d = ImageDraw.Draw(im); ep = random.randint(3, 8)
    for trait in style:
        pts = [(x * larg + random.gauss(0, bruit), y + random.gauss(0, bruit)) for x, y in trait]
        pts = [(18 + 60 * (x - pente * (y - 0.5)), 14 + 64 * y) for x, y in Lisser(pts)]
        d.line(pts, fill=255, width=ep, joint='curve')
    im = im.rotate(random.uniform(-10, 10), resample=Image.BILINEAR)
    taille = random.randint(22, 60)
    im = im.resize((taille, taille), Image.BILINEAR)
    if random.random() < 0.3: im = im.filter(ImageFilter.GaussianBlur(random.uniform(0.3, 0.8)))
    a = np.asarray(im, np.float32) / 255.0
    a[a < 0.12] = 0
    return Normaliser(a)

def Imprime(ch):
    """Chiffre imprimé (police de la CMR) : FG imprime les palettes prévues en gras."""
    nom = random.choice(['LiberationSans-Bold.ttf', 'LiberationSans-Regular.ttf', 'LiberationSans-Bold.ttf'])
    f = ImageFont.truetype(os.path.join(POLICES, nom), random.randint(18, 44))
    im = Image.new('L', (80, 80), 0); d = ImageDraw.Draw(im)
    d.text((15, 5), ch, fill=255, font=f)
    im = im.rotate(random.uniform(-4, 4), resample=Image.BILINEAR)
    if random.random() < 0.5: im = im.filter(ImageFilter.GaussianBlur(random.uniform(0.3, 1.0)))
    a = np.asarray(im, np.float32) / 255.0
    a[a < 0.12] = 0
    return Normaliser(a)

def Trait(d, w, h, ep):
    d.line([(random.uniform(0, w), random.uniform(0, h)), (random.uniform(0, w), random.uniform(0, h))], fill=255, width=ep)

def PasUnChiffre(images):
    """Rature, tiret, barre, croix, gribouillis, deux chiffres l'un sur l'autre, tache."""
    genre = random.randrange(8)
    im = Image.new('L', (84, 84), 0); d = ImageDraw.Draw(im); ep = random.randint(3, 9)
    if genre == 0:      # chiffre barré
        base = Image.fromarray(images[random.randrange(len(images))]).resize((84, 84), Image.BILINEAR)
        im.paste(base); d = ImageDraw.Draw(im)
        for _ in range(random.randint(1, 3)):
            y = random.uniform(20, 64)
            d.line([(random.uniform(0, 20), y + random.uniform(-15, 15)), (random.uniform(64, 84), y + random.uniform(-15, 15))], fill=255, width=ep)
    elif genre == 1:    # tiret
        y = random.uniform(35, 49); d.line([(random.uniform(5, 25), y), (random.uniform(55, 80), y + random.uniform(-6, 6))], fill=255, width=ep)
    elif genre == 2:    # barre penchée « / » nettement inclinée
        a = math.radians(random.choice([1, -1]) * random.uniform(35, 70)); l = random.uniform(25, 40)
        d.line([(42 - l * math.sin(a), 42 + l * math.cos(a)), (42 + l * math.sin(a), 42 - l * math.cos(a))], fill=255, width=ep)
    elif genre == 3:    # chiffre recouvert d'une croix (une croix seule est la classe 11)
        base = Image.fromarray(images[random.randrange(len(images))]).resize((84, 84), Image.BILINEAR)
        im.paste(base); d = ImageDraw.Draw(im)
        d.line([(10, 10), (74, 74)], fill=255, width=ep); d.line([(74, 10), (10, 74)], fill=255, width=ep)
    elif genre == 4:    # gribouillis
        pts = [(random.uniform(5, 79), random.uniform(5, 79)) for _ in range(random.randint(6, 14))]
        d.line(pts, fill=255, width=ep)
    elif genre == 5:    # deux chiffres superposés
        for _ in range(2):
            b = Image.fromarray(images[random.randrange(len(images))]).resize((84, 84), Image.BILINEAR)
            b = b.transform(b.size, Image.AFFINE, (1, 0, random.uniform(-12, 12), 0, 1, random.uniform(-8, 8)))
            im = Image.fromarray(np.maximum(np.asarray(im), np.asarray(b)))
    elif genre == 6:    # tache / remplissage
        x, y = random.uniform(10, 40), random.uniform(10, 40)
        d.ellipse([x, y, x + random.uniform(25, 44), y + random.uniform(25, 44)], fill=255)
    else:               # gros trait de rature horizontal sur plusieurs chiffres
        for _ in range(random.randint(2, 5)): Trait(d, 84, 84, ep)
    taille = random.randint(22, 60)
    im = im.resize((taille, taille), Image.BILINEAR)
    a = np.asarray(im, np.float32) / 255.0
    a[a < 0.12] = 0
    return Normaliser(a)

X_mnist = lire_images('train-images-idx3-ubyte.gz'); y_mnist = lire_etiquettes('train-labels-idx1-ubyte.gz')
X_test = lire_images('t10k-images-idx3-ubyte.gz'); y_test = lire_etiquettes('t10k-labels-idx1-ubyte.gz')

UNS = np.nonzero(y_mnist == 1)[0]; SEPTS = np.nonzero(y_mnist == 7)[0]
UNS_T = np.nonzero(y_test == 1)[0]; SEPTS_T = np.nonzero(y_test == 7)[0]

def Croix():
    """Croix « X » écrite à la main (classe 11 = 0 palette) : deux traits qui se croisent, droits ou courbes, le
    croisement n'importe où, parfois avec une petite boucle au bout d'un trait."""
    im = Image.new('L', (96, 96), 0); d = ImageDraw.Draw(im); ep = random.randint(3, 8)
    j = lambda v, a=0.18: v + random.uniform(-a, a)
    genre = random.randrange(6)
    if genre >= 4:       # croisement tout près d'un bout (« < » croisé, vraies croix des chauffeurs), parfois sans lever le stylo
        xa, ya = random.uniform(-0.05, 0.18), random.uniform(0.5, 0.9)
        xb, yb = random.uniform(-0.05, 0.18), random.uniform(0.1, 0.5)
        traits = [[(j(1.0, 0.12), j(0.0, 0.15)), (xa, ya)], [(xb, yb), (j(0.95, 0.12), j(1.0, 0.1))]]
        if random.random() < 0.5: traits = [traits[0] + [(xa + random.uniform(-0.05, 0.1), min(1.0, ya + random.uniform(0.05, 0.2)))]] + traits[1:]
        if random.random() < 0.4: traits = [traits[0] + [(xb, yb)] + traits[1][1:]]
        if random.random() < 0.5: traits = [[(1 - x, y) for x, y in t] for t in traits]
        if random.random() < 0.3: traits = [[(y, x) for x, y in t] for t in traits]
    elif genre < 3:
        cx = random.uniform(0.15, 0.85)   # abscisse du croisement : les traits ne vont pas forcément d'un coin à l'autre
        t1 = [(j(0.0), j(0.0)), (j(1.0), j(1.0))]; t2 = [(j(1.0), j(0.0)), (j(0.0), j(1.0))]
        if genre == 1:   # croisement décalé : une branche courte
            t1 = [(j(cx - 0.35, 0.1), j(0.05)), (j(1.0), j(1.0))]; t2 = [(j(1.0), j(0.0)), (j(cx - 0.35, 0.1), j(0.95))]
        if genre == 2:   # traits un peu courbes
            t1 = [t1[0], (j(0.5, 0.1), j(0.5, 0.1)), t1[1]]; t2 = [t2[0], (j(0.5, 0.1), j(0.5, 0.1)), t2[1]]
        traits = [t1, t2]
    else:                # croisement décalé, bout du trait en petite boucle (« X » tracé vite)
        cx = random.uniform(0.15, 0.5)
        traits = [[(j(cx - 0.3, 0.1), j(0.05)), (j(1.0), j(1.0))],
                  [(j(1.0), j(0.0)), (j(cx - 0.3, 0.08), j(0.88, 0.06)), (j(cx - 0.32, 0.05), j(1.0, 0.04)), (j(cx - 0.15, 0.05), j(0.97, 0.04))]]
    larg = random.uniform(0.6, 1.4); pente = random.uniform(-0.3, 0.3)
    for t in traits:
        pts = [(18 + 60 * (x * larg - pente * (y - 0.5)), 14 + 64 * y) for x, y in Lisser(t)]
        d.line(pts, fill=255, width=ep, joint='curve')
    im = im.rotate(random.uniform(-15, 15), resample=Image.BILINEAR)
    taille = random.randint(22, 60)
    im = im.resize((taille, taille), Image.BILINEAR)
    if random.random() < 0.3: im = im.filter(ImageFilter.GaussianBlur(random.uniform(0.3, 0.8)))
    a = np.asarray(im, np.float32) / 255.0
    a[a < 0.12] = 0
    return Normaliser(a)

def Morceau(args):
    """Une part des exemples (les parts sont construites en parallèle, chacune avec sa graine)."""
    graine, partie, nb_deformes, nb_imprimes, nb_autres, nb_europeens, nb_stylo, nb_croix = args
    random.seed(graine)
    X, Y = [], []
    if partie == 0:
        for i in range(len(X_mnist)):
            X.append(Normaliser(X_mnist[i].astype(np.float32) / 255.0)); Y.append(int(y_mnist[i]))
    for _ in range(nb_deformes):
        i = random.randrange(len(X_mnist)); X.append(Deformer(X_mnist[i])); Y.append(int(y_mnist[i]))
    for _ in range(nb_imprimes):
        ch = random.randrange(10); X.append(Imprime(str(ch))); Y.append(ch)
    for _ in range(nb_autres):
        X.append(PasUnChiffre(X_mnist)); Y.append(10)
    for _ in range(nb_europeens):
        ch = random.choice([1, 1, 7]); i = random.choice(UNS if ch == 1 else SEPTS)
        X.append(Deformer(Europeen(X_mnist[i], ch))); Y.append(ch)
    for _ in range(nb_stylo):
        ch = random.randrange(10); X.append(AuStylo(ch)); Y.append(ch)
    for _ in range(nb_croix):
        X.append(Croix()); Y.append(11)
    return X, Y

def Construire(nb_deformes, nb_imprimes, nb_autres, nb_europeens, nb_stylo, nb_croix, parts=8):
    from multiprocessing import Pool
    t = [(1000 + k, k, nb_deformes // parts, nb_imprimes // parts, nb_autres // parts, nb_europeens // parts, nb_stylo // parts, nb_croix // parts) for k in range(parts)]
    with Pool() as pool: r = pool.map(Morceau, t)
    X = [x for xs, _ in r for x in xs]; Y = [y for _, ys in r for y in ys]
    return np.stack(X).reshape(len(X), 784).astype(np.float32), np.array(Y)

print('construction…', flush=True)
X, Y = Construire(90000, 15000, 45000, 24000, 60000, 20000)
Xt = np.stack([Normaliser(x.astype(np.float32) / 255.0) for x in X_test]).reshape(-1, 784)
Xd = np.stack([Deformer(x) for x in X_test]).reshape(-1, 784)
Xn = np.stack([PasUnChiffre(X_test) for _ in range(3000)]).reshape(-1, 784)
ie = [random.choice(UNS_T) for _ in range(1500)] + [random.choice(SEPTS_T) for _ in range(1500)]
Xe = np.stack([Deformer(Europeen(X_test[i], int(y_test[i]))) for i in ie]).reshape(-1, 784); ye = y_test[ie]
random.seed(777)
ys = np.array([random.randrange(10) for _ in range(5000)]); Xs = np.stack([AuStylo(int(c)) for c in ys]).reshape(-1, 784)
Xc = np.stack([Croix() for _ in range(3000)]).reshape(-1, 784)
print('exemples', X.shape, flush=True)

# Réseau : 784 → 256 → 128 → 12 (ReLU), Adam, entropie croisée. Classes : 0–9, 10 = pas un chiffre, 11 = croix.
tailles = [784, 256, 128, 12]
W = [rng.normal(0, math.sqrt(2 / tailles[i]), (tailles[i], tailles[i + 1])).astype(np.float32) for i in range(3)]
B = [np.zeros(tailles[i + 1], np.float32) for i in range(3)]
mW = [np.zeros_like(w) for w in W]; vW = [np.zeros_like(w) for w in W]
mB = [np.zeros_like(b) for b in B]; vB = [np.zeros_like(b) for b in B]

def Avant(x):
    a = [x]
    for i in range(3):
        z = a[-1] @ W[i] + B[i]
        a.append(np.maximum(z, 0) if i < 2 else z)
    return a

def Probas(z):
    z = z - z.max(1, keepdims=True); e = np.exp(z); return e / e.sum(1, keepdims=True)

pas = 0
for epoque in range(20):
    lr = 1e-3 if epoque < 10 else (3e-4 if epoque < 16 else 1e-4)
    ordre = rng.permutation(len(X))
    for k in range(0, len(X), 128):
        idx = ordre[k:k + 128]; x = X[idx]; y = Y[idx]
        # bruit léger de scan
        x = np.clip(x + rng.normal(0, 0.03, x.shape).astype(np.float32) * (x > 0), 0, 1)
        a = Avant(x); p = Probas(a[-1])
        g = p; g[np.arange(len(y)), y] -= 1; g /= len(y)
        pas += 1
        for i in (2, 1, 0):
            gW = a[i].T @ g; gB = g.sum(0)
            if i > 0: g = (g @ W[i].T) * (a[i] > 0)
            for (P, G, M, V) in ((W, gW, mW, vW), (B, gB, mB, vB)):
                M[i] = 0.9 * M[i] + 0.1 * G; V[i] = 0.999 * V[i] + 0.001 * G * G
                P[i] -= lr * (M[i] / (1 - 0.9 ** pas)) / (np.sqrt(V[i] / (1 - 0.999 ** pas)) + 1e-8)
    def Precision(x, y): return (Probas(Avant(x)[-1]).argmax(1) == y).mean()
    print(f'époque {epoque}: mnist {Precision(Xt, y_test):.4f}  déformés {Precision(Xd, y_test):.4f}  non-chiffres {Precision(Xn, np.full(len(Xn), 10)):.4f}  1/7 français {Precision(Xe, ye):.4f}  stylo {Precision(Xs, ys):.4f}  croix {Precision(Xc, np.full(len(Xc), 11)):.4f}', flush=True)

# Taux d'erreur parmi les lectures sûres, selon le seuil : c'est ce qui compte (le reste part en « doute »).
for seuil in (0.9, 0.95, 0.98, 0.99):
    for nom, x, y in (('mnist', Xt, y_test), ('déformés', Xd, y_test), ('1/7 français', Xe, ye), ('stylo', Xs, ys)):
        p = Probas(Avant(x)[-1]); c = p.max(1) >= seuil; ok = p.argmax(1) == y
        print(f'seuil {seuil} {nom}: sûrs {c.mean():.3f}, erreurs parmi les sûrs {(~ok[c]).mean():.4f}')
    p = Probas(Avant(Xn)[-1]); c = (p.max(1) >= seuil) & (p.argmax(1) < 10)
    print(f'seuil {seuil} non-chiffres lus comme un chiffre sûr : {c.mean():.4f}')
    p = Probas(Avant(Xc)[-1]); print(f'seuil {seuil} croix lues croix sûres : {((p.max(1) >= seuil) & (p.argmax(1) == 11)).mean():.3f}')
    for nom, x in (('mnist', Xt), ('stylo', Xs), ('non-chiffres', Xn)):
        p = Probas(Avant(x)[-1]); print(f'seuil {seuil} {nom} lus croix sûre (= 0 à tort) : {((p.max(1) >= seuil) & (p.argmax(1) == 11)).mean():.4f}')

with open(SORTIE, 'wb') as f:
    f.write(b'FGCH1')
    for i in range(3):
        f.write(struct.pack('<ii', *W[i].shape)); f.write(W[i].astype('<f4').tobytes()); f.write(B[i].astype('<f4').tobytes())
print('poids écrits', os.path.getsize(SORTIE), 'octets')
