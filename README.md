# BruzhaH_tema09
## 1.Imagini cu transparență vs fără
- Fără transparență (JPEG): textura acoperă complet poligonul, nu e nevoie de blending.  
- Cu transparență (PNG): necesită GL_BLEND (ex. SRC_ALPHA, ONE_MINUS_SRC_ALPHA) și desenare în ordine; depth testing poate crea artefacte.
## 2.Formate care pot fi folosite
- Comune: PNG, JPEG, BMP, TGA.  
- Pentru GPU/performanță: DDS, KTX/KTX2, formate comprimate (ETC/ASTC/PVRTC).
## 3.Ce se întâmplă când modifici culoarea prin RGB
- În shader, multiplicarea texturii cu o culoare (uColor) aplică un "tint".  
- R/G/B=0 blochează canalul respectiv; valori >1 cresc luminozitatea (atenție la spațiul sRGB).
## 4.Diferențe între scena texturată cu iluminare activată sau dezactivată
- Iluminare dezactivată: textura se afișează direct (flat, fără umbre/reflexii).  
- Iluminare activată: textura este combinată cu calcule de lumină (diffuse/specular), rezultatul depinde de normale, poziții și parametri de material.
