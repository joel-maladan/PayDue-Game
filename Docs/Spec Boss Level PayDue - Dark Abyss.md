# Spec Boss Level PayDue — Dark Abyss

Dec 13, 2026 · @Radja Ramadhan

## Ringkasan

Boss level Hari 3 di Dark Abyss adalah pertarungan side POV 2–3 menit melawan ikan raksasa berlengan gurita yang selalu menghadap layar (gaya Moon Lord di Terraria). Pemain menghancurkan 3 kelemahan secara berurutan lewat harpoon dan gauge, lalu menangkap boss dengan jala. Spec ini memecah level menjadi 7 bagian yang bisa dikerjakan dan diuji terpisah.

### Problem Statement

PayDue butuh klimaks di Hari 3 yang terasa seperti boss fight sungguhan, tapi harus selesai sebelum fitur dibekukan 21 Desember. Tim hanya punya dua programmer, satu art lead yang juga memegang sprite boss, dan mekanik Hari 1 (gerak, harpoon slow-mo, gauge, oksigen) yang sudah jadi. Dokumen perencanaan baru menetapkan syarat umum: tiga fase, serangan mengurangi oksigen, boss ditangkap saat lengah, oksigen habis mengulang boss. Belum ada rancangan pola, kelemahan, atau aturan yang bisa langsung dibangun.

### Solution

Boss dibangun di atas mekanik Hari 1 tanpa kontrol baru. Siklusnya selalu sama: bertahan dari pola serangan, boss lengah, kelemahan menyala, harpoon menancap, gauge. Tiga gauge berhasil menghancurkan satu kelemahan dan memindahkan fase. Setelah kelemahan ketiga hancur, boss pingsan dan ditangkap dengan jala lewat satu gauge final.

| Bagian | Isi | Pemilik utama |
| --- | --- | --- |
| 1. Arena dan kamera | Arena \~1,5 layar, kamera follow, intro 3 detik | Fais (layout), Radja |
| 2. Tubuh boss | Rig modular badan + 8 lengan, ukuran, gerak melayang | Reva (sprite), Radja (rig) |
| 3. Pola serangan | Bola kipas, laser menyapu, ledakan delay, telegraph | Radja, May (efek) |
| 4. Kelemahan dan gauge | Jendela lengah, harpoon, gauge 3 segmen | Radja |
| 5. Oksigen dan damage | Drain pelan, -15% per hit, karang pelindung | Radja, Fais (angka) |
| 6. Fase dan alur | Transisi, penangkapan, kalah dan ulang | Radja |
| 7. Feedback tanpa HUD | Efek Unity, sprite rusak, audio | Radja, Reva, May |

### Seam pengujian

Usulan: **satu seam baru di level tertinggi**, yaitu otak boss (BossBrain) sebagai kelas C# biasa tanpa MonoBehaviour. Ia menerima waktu berjalan dan kejadian (gauge berhasil, gauge gagal, oksigen habis), lalu mengeluarkan state: fase, kelemahan aktif, segmen tersisa, pola yang sedang jalan, lengah atau tidak. Semua aturan di Bagian 3, 4 dan 6 diuji lewat seam ini dengan Unity Test Framework (EditMode, sudah terpasang versi 1.6.0).

Seam yang sudah ada dipakai ulang, bukan dibuat baru: callback berhasil/gagal di gauge, kejadian oksigen habis di OxygenSystem, dan event harpoon. Bagian visual (rig, efek, kamera) diuji manual lewat tester berbasis tombol seperti InventoryDataTester.

## Bagian 1 — Arena, kamera, dan intro

Arena Dark Abyss selebar sekitar 1,5 layar, dikelilingi dinding di empat sisi. Kamera mengikuti Acep pelan seperti di Terraria. Saat pemain masuk, ada intro 3 detik sebelum kontrol diberikan.

### User Stories

1. Sebagai pemain, aku ingin masuk ke arena boss langsung dari pintu boss di The Trench, supaya alur Hari 3 terasa menyambung.
2. Sebagai pemain, aku ingin kamera menyorot boss yang muncul dari gelap selama sekitar 3 detik, supaya aku tahu ini pertarungan puncak.
3. Sebagai pemain, aku ingin nama boss tampil saat intro, supaya boss terasa punya identitas.
4. Sebagai pemain, aku ingin kontrol langsung kembali setelah intro tanpa harus menekan tombol, supaya ritmenya tidak terputus.
5. Sebagai pemain, aku ingin intro bisa dilewati saat mengulang boss, supaya aku tidak menonton hal yang sama tiap gagal.
6. Sebagai pemain, aku ingin kamera mengikuti Acep dengan halus, supaya aku bisa menghindar ke sisi arena yang tidak terlihat penuh.
7. Sebagai pemain, aku ingin boss tetap terlihat (setidaknya sebagian) di layar, supaya aku bisa membaca telegraph serangan.
8. Sebagai pemain, aku ingin dinding arena jelas terlihat, supaya aku tahu batas ruang menghindar.
9. Sebagai pemain, aku ingin arena gelap tapi Acep dan serangan tetap terbaca, supaya suasana laut dalam tidak mengorbankan gameplay.
10. Sebagai level designer, aku ingin arena dibangun graybox dulu dengan ukuran final, supaya pola serangan bisa diuji sebelum aset siap.

### Keputusan implementasi

- Scene arena berdiri sendiri, dimuat dari pintu boss di dungeon. Kalau mini puzzle pintu boss dipotong, pintu terbuka otomatis setelah 3 artefak.
- Ukuran arena sekitar 1,5 lebar layar dan sedikit lebih tinggi dari layar. Batas kamera dikunci ke batas arena supaya kamera tidak menampilkan area di luar dinding.
- Kamera mengikuti Acep dengan smoothing. Titik fokus digeser sedikit ke arah boss supaya boss tidak keluar layar terlalu lama.
- Intro: kontrol dikunci, kamera pan ke boss, boss muncul dari gelap (fade lewat pencahayaan 2D), nama boss tampil, lalu kamera kembali ke Acep dan kontrol dibuka. Total sekitar 3 detik.
- Intro hanya diputar penuh di percobaan pertama. Percobaan ulang memakai intro singkat (sekitar 1 detik) atau langsung mulai.
- Visual Dark Abyss memakai recolor background Sunpetall dan pencahayaan gelap di Unity (URP 2D Light), sesuai rencana aset.
- Oksigen tidak berkurang selama intro.

### Pengujian

- Manual: masuk dari pintu boss, intro selesai dalam sekitar 3 detik, kontrol kembali, oksigen tidak berkurang selama intro.
- Manual: berenang ke keempat sudut arena, kamera tidak menampilkan area di luar dinding, boss tetap terbaca.
- Seam BossBrain: state awal setelah intro adalah fase 1, siklus serangan pertama, kelemahan belum menyala.

## Bagian 2 — Tubuh boss: rig, ukuran, gerak

Boss adalah ikan raksasa bermulut lebar dengan 8 lengan gurita (4 di tiap sisi), digambar menghadap depan sesuai sketsa Reva. Tingginya sekitar 60% tinggi layar. Ia dianimasikan secara modular di Unity dan melayang mengikuti Acep secara horizontal.

### User Stories

1. Sebagai pemain, aku ingin boss selalu menghadap layar, supaya terasa seperti dewa laut yang mengawasiku dari depan.
2. Sebagai pemain, aku ingin boss cukup besar (sekitar 60% tinggi layar), supaya terasa mengancam tapi masih menyisakan ruang menghindar.
3. Sebagai pemain, aku ingin lengan boss terus bergoyang, supaya boss terasa hidup walau sedang diam.
4. Sebagai pemain, aku ingin boss melayang pelan mengikuti posisiku, supaya aku tidak bisa bersembunyi di satu sudut terus.
5. Sebagai pemain, aku ingin boss berhenti bergerak saat menembak, supaya serangannya bisa kubaca dan kuhindari.
6. Sebagai pemain, aku ingin menyentuh badan atau lengan boss melukaiku, supaya aku menjaga jarak.
7. Sebagai pemain, aku ingin bonggol di 2 lengan atas, titik sensor di samping mata, dan tenggorokan terlihat jelas sebagai bagian tubuh, supaya aku tahu apa yang nanti kuincar.
8. Sebagai art lead, aku ingin menggambar boss sebagai potongan terpisah, supaya tidak perlu frame-by-frame untuk tiap animasi.
9. Sebagai programmer, aku ingin rig boss mirip rig modular Acep, supaya pola kodenya bisa dipakai ulang.

### Keputusan implementasi

- Potongan sprite: badan (kepala, mulut, sirip punggung, ekor), rahang/mulut yang bisa membuka, 8 lengan masing-masing dari beberapa segmen, 2 bonggol di ujung lengan teratas, titik-titik sensor di samping mata sebagai potongan sendiri supaya bisa menyala dan padam.
- Lengan bergoyang lewat kode (gelombang sinus per segmen dengan fase berbeda), tanpa animasi gambar. Pendekatannya sama dengan rig modular Acep yang sudah ada.
- Sprite tidak diputar. Boss selalu tegak menghadap layar.
- Gerak: boss melayang horizontal menuju posisi X Acep dengan kecepatan terbatas dan smoothing. Posisi vertikal tetap di bagian atas-tengah arena dengan sedikit naik-turun. Saat sebuah pola sedang ditembakkan, boss berhenti total.
- Collider kontak menutupi badan dan setiap lengan. Kontak memakai aturan damage yang sama dengan serangan (Bagian 5).
- Mulut punya tiga keadaan: tertutup, terbuka saat mengisi bola, terbuka lebar di fase 3 (laser dan tenggorokan terlihat).
- Rig boss hanya membaca state dari BossBrain (fase, pola aktif, lengah, kelemahan aktif) dan tidak menyimpan aturan permainan sendiri.

### Pengujian

- Seam BossBrain: target X boss mengikuti X Acep saat tidak menyerang, dan tidak berubah selama pola berjalan.
- Manual: boss tidak pernah menutup lebih dari sekitar 60% tinggi layar, lengan bergoyang tanpa patah sambungan, kontak dengan lengan mengurangi oksigen.
- Manual: dengan sprite sementara (kotak dan garis) semua titik kelemahan sudah bisa dikenali posisinya.

## Bagian 3 — Pola serangan

Boss punya tiga pola: bola kipas dari mulut, laser menyapu dari sensor (pindah ke mulut di fase 3), dan ledakan delay dari hantaman lengan. Pola bertumpuk per fase, tapi tidak pernah lebih dari 2 pola sekaligus. Tiap serangan diberi telegraph visual dan suara sekitar 0,8 detik.

| Fase | Pola tersedia | Sumber laser |
| --- | --- | --- |
| 1 | Bola kipas | — |
| 2 | Bola kipas, laser menyapu | Titik sensor di samping mata |
| 3 | Bola kipas, laser menyapu, ledakan delay | Mulut terbuka lebar |

### User Stories

1. Sebagai pemain, aku ingin setiap serangan didahului tanda visual dan suara sekitar 0,8 detik, supaya aku bisa menghindar dengan membaca, bukan menebak.
2. Sebagai pemain, aku ingin bola kipas punya celah yang bisa kulewati, supaya menghindar terasa adil.
3. Sebagai pemain, aku ingin melihat mulut boss mengisi cahaya sebelum bola keluar, supaya aku tahu bola akan datang.
4. Sebagai pemain, aku ingin laser menampilkan garis tipis merah sebelum menyala, supaya aku tahu arah awalnya.
5. Sebagai pemain, aku ingin laser menyapu pelan sekitar 90°, supaya aku bisa berenang mengikuti celahnya.
6. Sebagai pemain, aku ingin lingkaran target muncul di posisiku sebelum ledakan, supaya aku tahu harus pindah.
7. Sebagai pemain, aku ingin ledakan delay datang 3 kali berturut-turut, supaya aku dipaksa terus bergerak.
8. Sebagai pemain, aku ingin melihat lengan boss menghantam ke arah lingkaran target, supaya ledakan terasa berasal dari boss.
9. Sebagai pemain, aku ingin fase 1 hanya berisi bola kipas, supaya aku belajar ritme dulu.
10. Sebagai pemain, aku ingin pola baru diperkenalkan sendirian dulu sebelum digabung, supaya aku sempat mempelajarinya.
11. Sebagai pemain, aku ingin siklus satu pola dan siklus kombo bergantian, supaya tekanannya naik-turun.
12. Sebagai pemain, aku ingin tidak pernah menghadapi lebih dari 2 pola sekaligus, supaya boss tetap bisa dimainkan.
13. Sebagai pemain, aku ingin di fase 3 laser keluar dari mulut yang terbuka lebar, supaya aku melihat tenggorokan sebagai sasaran berikutnya.
14. Sebagai pemain, aku ingin serangan balasan cepat muncul saat gauge gagal, supaya kegagalan terasa ada akibatnya.
15. Sebagai level designer, aku ingin angka tiap pola (jumlah bola, sudut, kecepatan, durasi) diatur dari satu tempat, supaya tuning tidak perlu membuka kode.

### Keputusan implementasi

- Tiap pola adalah modul terpisah dengan antarmuka yang sama: mulai, berjalan, selesai. BossBrain memilih pola, rig dan modul pola hanya menjalankannya.
- Satu siklus berisi 2–3 serangan, lalu boss lengah (Bagian 4). Urutan siklus per fase ditulis sebagai daftar data, bukan acak murni, supaya bisa diatur dan diuji.
- Aturan campur: siklus tunggal dan siklus kombo bergantian. Siklus kombo menjalankan paling banyak 2 pola bersamaan. Pola yang baru muncul di sebuah fase selalu tampil sendirian di siklus pertamanya.
- Bola kipas: 5–7 bola dalam sudut kipas, diarahkan ke Acep, dengan minimal satu celah selebar badan Acep. Telegraph: mulut terbuka dan bersinar.
- Laser menyapu: garis telegraph merah tipis ke arah awal, lalu laser menyala dan berputar sekitar 90°. Arah putar dipilih supaya sapuan melewati posisi Acep. Collider laser berupa garis panjang yang ikut berputar.
- Ledakan delay: lingkaran target di posisi Acep saat itu, meledak sekitar 1 detik kemudian, 3 kali berurutan dengan jeda singkat. Lengan terdekat dianimasikan menghantam ke lingkaran. Ledakan memakai collider lingkaran yang aktif sesaat.
- Serangan balasan saat gauge gagal: satu bola kipas cepat dengan telegraph lebih pendek, lalu siklus normal berlanjut.
- Telegraph sekitar 0,8 detik untuk semua pola, ditandai visual dan SFX. Selama telegraph dan eksekusi, boss berhenti bergerak.
- Proyektil memakai pool objek, tidak di-instantiate tiap tembakan. Proyektil hilang saat menyentuh dinding arena atau karang.
- Semua angka pola disimpan di ScriptableObject konfigurasi boss (lihat Lampiran).
- Pemanggilan ikan kecil adalah Bonus dan tidak termasuk pola inti. Kalau dibuat, ia memakai antarmuka pola yang sama.

### Pengujian

- Seam BossBrain: fase 1 hanya pernah memilih bola kipas.
- Seam BossBrain: tidak ada siklus yang menjalankan lebih dari 2 pola bersamaan di fase mana pun.
- Seam BossBrain: siklus pertama yang memuat pola baru di sebuah fase hanya berisi pola itu.
- Seam BossBrain: di fase 3, sumber laser bernilai mulut, bukan sensor.
- Seam BossBrain: kejadian gauge gagal memicu serangan balasan sebelum siklus berikutnya.
- Manual: dengan graybox, setiap pola bisa dihindari tanpa terkena oleh tester yang belum pernah melihatnya, setelah paling banyak 2 kali percobaan.

## Bagian 4 — Kelemahan, jendela lengah, harpoon, gauge

Setiap fase punya satu kelemahan dengan 3 segmen. Kelemahan hanya bisa dikenai saat boss lengah, yaitu 3–4 detik setelah satu siklus serangan selesai. Acep menembakkan harpoon dengan bidik slow-mo yang dibatasi. Setelah harpoon menancap, gauge dimulai dan boss tetap lengah sampai gauge selesai.

| Fase | Kelemahan | Cara menyala | Segmen |
| --- | --- | --- | --- |
| 1 | Bonggol di 2 lengan teratas | Kiri dan kanan bergantian, satu per jendela lengah | 3 (dibagi bersama) |
| 2 | Titik sensor di samping mata | Semua titik menyala sebagai satu sasaran | 3 |
| 3 | Tenggorokan | Mulut terbuka lebar | 3 |

### User Stories

1. Sebagai pemain, aku ingin tahu dengan jelas kapan boss lengah, supaya aku tahu kapan harus menyerang.
2. Sebagai pemain, aku ingin kelemahan yang aktif menyala terang saat boss lengah, supaya aku tahu harus membidik ke mana.
3. Sebagai pemain, aku ingin di fase 1 bonggol kiri dan kanan menyala bergantian, supaya aku harus berpindah posisi.
4. Sebagai pemain, aku ingin harpoon yang mengenai boss di luar jendela lengah memantul dengan bunyi "clink", supaya aku belajar menunggu.
5. Sebagai pemain, aku ingin bidik slow-mo tetap ada di boss fight, supaya membidik titik kecil tetap mungkin.
6. Sebagai pemain, aku ingin slow-mo dibatasi sekitar 1,5 detik dengan cooldown 3 detik, supaya tidak jadi cara curang menghindari serangan.
7. Sebagai pemain, aku ingin gauge langsung muncul saat harpoon menancap di kelemahan, supaya alurnya sama dengan menangkap ikan di Hari 1.
8. Sebagai pemain, aku ingin boss tidak menyerang selama gauge berlangsung, supaya aku bisa fokus ke gauge.
9. Sebagai pemain, aku ingin satu gauge berhasil menghapus satu segmen, supaya progresku terasa per langkah.
10. Sebagai pemain, aku ingin gauge makin sulit di fase berikutnya, supaya tantangannya naik.
11. Sebagai pemain, aku ingin gauge yang gagal tidak menghapus segmen yang sudah kuhancurkan, supaya aku tidak merasa dihukum berlebihan.
12. Sebagai pemain, aku ingin gauge gagal memicu serangan balasan cepat, supaya ada risiko nyata.
13. Sebagai pemain, aku ingin jendela lengah yang terlewat tanpa tembakan langsung diikuti siklus serangan berikutnya, supaya ritmenya tetap jalan.
14. Sebagai programmer, aku ingin gauge boss memakai gauge yang sama dengan Hari 1 dengan parameter kesulitan, supaya tidak ada dua sistem gauge.

### Keputusan implementasi

- BossBrain memegang state lengah. Lengah dimulai setelah siklus selesai dan berlangsung 3–4 detik. Kalau harpoon menancap di kelemahan aktif, lengah dibekukan sampai gauge selesai.
- Harpoon memakai sistem harpoon yang sudah ada. Kelemahan adalah target yang bisa ditancapi hanya saat lengah dan hanya kalau ia kelemahan aktif. Target lain di tubuh boss memantulkan harpoon tanpa efek.
- Fase 1: BossBrain memilih bonggol kiri atau kanan per jendela lengah secara bergantian. Ketiga segmen dihitung bersama, bukan per bonggol.
- Slow-mo bidik di scene boss dibatasi: durasi maksimal sekitar 1,5 detik, lalu cooldown sekitar 3 detik. Batasan ini hanya berlaku di boss, Stage 1 tidak berubah.
- Saat gauge berjalan: Acep diam di tempat, serangan dan proyektil yang masih terbang dibersihkan atau dibekukan, oksigen tetap berkurang pelan.
- Gauge boss memakai komponen gauge Hari 1 dengan parameter kesulitan per fase: lebar zona sukses mengecil dan kekuatan tarikan boss membesar (angka di Lampiran).
- Hasil gauge dikirim ke BossBrain sebagai kejadian berhasil atau gagal. Berhasil: segmen berkurang satu, lalu siklus berikutnya. Gagal: segmen tetap, serangan balasan, lalu siklus berikutnya.
- Segmen ketiga hancur memicu transisi fase (Bagian 6), bukan siklus berikutnya.

### Pengujian

- Seam BossBrain: kelemahan tidak bisa ditancapi saat tidak lengah.
- Seam BossBrain: lengah tidak berakhir selama gauge berjalan, walau waktunya sudah lewat.
- Seam BossBrain: gauge berhasil mengurangi segmen tepat satu, gauge gagal tidak mengubah segmen.
- Seam BossBrain: di fase 1, bonggol aktif bergantian kiri dan kanan di setiap jendela lengah.
- Seam BossBrain: tiga gauge berhasil di satu fase memindahkan boss ke fase berikutnya.
- Manual: slow-mo berhenti setelah sekitar 1,5 detik dan tidak bisa dipakai lagi selama cooldown, dan Stage 1 tidak ikut terpengaruh.
- Manual: harpoon ke badan boss di luar lengah memantul dengan bunyi dan percikan.

## Bagian 5 — Oksigen, damage, karang pelindung

Oksigen adalah nyawa Acep di boss fight. Oksigen berkurang pelan tiap detik dan turun 15% setiap kali Acep terkena serangan atau menyentuh boss. Setelah terkena, Acep kebal 1 detik dan sedikit terpental. Gelembung oksigen muncul di setiap pergantian fase, dan 2–3 karang di arena bisa dipakai berlindung sampai hancur.

### User Stories

1. Sebagai pemain, aku ingin oksigen tetap berkurang pelan di arena, supaya ada tekanan waktu.
2. Sebagai pemain, aku ingin oksigen di arena berkurang lebih lambat daripada di Stage 1, supaya fokusku ke menghindar.
3. Sebagai pemain, aku ingin setiap serangan yang kena mengurangi oksigen 15%, supaya aku tahu berapa kesalahan yang masih bisa kutanggung.
4. Sebagai pemain, aku ingin menyentuh badan atau lengan boss juga mengurangi 15%, supaya aturannya konsisten.
5. Sebagai pemain, aku ingin kebal sekitar 1 detik setelah terkena, supaya aku tidak kehilangan banyak oksigen sekaligus.
6. Sebagai pemain, aku ingin Acep sedikit terpental dan layar bergetar saat terkena, supaya aku merasakan pukulannya.
7. Sebagai pemain, aku ingin Acep berkedip selama kebal, supaya aku tahu sedang aman.
8. Sebagai pemain, aku ingin gelembung oksigen muncul tiap pergantian fase, supaya aku punya napas jeda.
9. Sebagai pemain, aku ingin gelembung itu harus kuambil sendiri, supaya mengambilnya terasa sebagai keputusan.
10. Sebagai pemain, aku ingin berlindung di balik karang dari laser dan bola, supaya ada pilihan selain berenang menghindar.
11. Sebagai pemain, aku ingin karang retak bertahap lalu hancur, supaya aku tidak bisa bersembunyi selamanya.
12. Sebagai pemain, aku ingin bar oksigen yang sama dengan Hari 1, supaya aku tidak perlu belajar UI baru.
13. Sebagai pemain, aku ingin oksigen yang habis langsung membawaku ke layar oksigen habis, supaya aku tahu aku kalah.

### Keputusan implementasi

- Memakai OxygenSystem yang sudah ada dengan laju drain khusus scene boss (lebih pelan dari Stage 1, angka di Lampiran). Drain dihentikan selama intro dan selama jeda transisi fase.
- Damage: satu titik masuk untuk semua sumber (bola, laser, ledakan, serangan balasan, kontak badan/lengan). Mengurangi 15% oksigen maksimum, lalu kebal sekitar 1 detik, knockback kecil menjauhi sumber, dan screen shake lewat CameraShake.
- Selama kebal, semua sumber damage diabaikan. Laser yang terus menyentuh tidak memberi damage per frame.
- Gelembung oksigen: 1–2 gelembung muncul di posisi yang bisa dijangkau saat transisi fase. Masing-masing memulihkan sekitar 25% (angka di Lampiran) dan tidak hilang sampai diambil atau fase berikutnya selesai.
- Karang pelindung: 2–3 objek dengan collider padat yang menghentikan bola dan laser. Tiap karang tahan beberapa hit (angka di Lampiran) dengan tampilan retak bertahap, lalu hancur. Ledakan delay tetap mengenai Acep walau di balik karang.
- Karang tidak pulih antar fase. Saat boss diulang, semua karang kembali utuh.
- Oksigen habis mengirim kejadian ke BossBrain dan memicu alur kalah (Bagian 6).

### Pengujian

- Seam BossBrain atau seam oksigen: satu hit mengurangi tepat 15%, dan hit kedua selama kebal tidak mengurangi apa pun.
- Seam oksigen: drain berhenti selama intro dan transisi fase.
- Seam oksigen: oksigen habis memicu kejadian kalah tepat sekali.
- Manual: laser yang menyapu melewati Acep hanya memberi satu hit.
- Manual: karang menghentikan bola dan laser, hancur setelah jumlah hit yang ditentukan, ledakan tetap tembus.
- Manual: gelembung muncul di setiap transisi fase dan memulihkan oksigen.

## Bagian 6 — Fase, transisi, penangkapan, kalah dan ulang

Boss berjalan sebagai satu mesin state di BossBrain: intro, tiga fase dengan siklus serang dan lengah, jeda transisi 2–3 detik di antara fase, lalu pingsan dan penangkapan dengan jala. Oksigen habis di state mana pun membawa pemain ke layar oksigen habis, lalu mengulang boss dari awal.

```text
Intro
  -> Fase(n).Serang      // 2-3 serangan sesuai daftar siklus
  -> Fase(n).Lengah      // 3-4 dtk, kelemahan aktif menyala
       harpoon menancap -> Fase(n).Gauge   // lengah dibekukan
         berhasil: segmen-1 -> (segmen>0 ? Fase(n).Serang : Transisi)
         gagal: SeranganBalasan -> Fase(n).Serang
       waktu habis -> Fase(n).Serang
  -> Transisi            // 2-3 dtk, kebal, gelembung, n+1
  -> (n==3 selesai) Pingsan -> GaugeFinal
       GaugeFinal berhasil -> Tertangkap
       GaugeFinal gagal -> GaugeFinal (ulang)
State apa pun + oksigen habis -> Kalah -> ulang dari Intro (singkat)
```

### User Stories

1. Sebagai pemain, aku ingin boss meraung dan layar bergetar saat sebuah kelemahan hancur, supaya aku tahu fase berganti.
2. Sebagai pemain, aku ingin boss kebal dan tidak menyerang selama jeda transisi 2–3 detik, supaya aku sempat bernapas.
3. Sebagai pemain, aku ingin kelemahan berikutnya menyala sebentar di akhir transisi, supaya aku tahu sasaran selanjutnya.
4. Sebagai pemain, aku ingin serangan di fase berikutnya terasa lebih padat, supaya tantangan naik.
5. Sebagai pemain, aku ingin boss pingsan setelah kelemahan ketiga hancur, supaya aku tahu saatnya menangkap.
6. Sebagai pemain, aku ingin melempar jala ke boss yang pingsan, supaya penutupnya memakai mekanik menangkap ikan seperti Hari 1.
7. Sebagai pemain, aku ingin gauge final paling sulit, supaya penangkapan terasa sebagai klimaks.
8. Sebagai pemain, aku ingin gauge final yang gagal cukup diulang tanpa boss bangun lagi, supaya aku tidak kehilangan seluruh progres di detik terakhir.
9. Sebagai pemain, aku ingin boss yang tertangkap menjadi ikan langka di hasil tangkapanku, supaya kemenangan berpengaruh ke uang di Lapak.
10. Sebagai pemain, aku ingin oksigen habis menampilkan layar oksigen habis, lalu mengulang boss dari awal, sesuai aturan game.
11. Sebagai pemain, aku ingin percobaan ulang memakai intro singkat, supaya aku cepat kembali bermain.
12. Sebagai pemain, aku ingin satu pertarungan lancar selesai dalam 2–3 menit, supaya boss tidak memakan jatah total game 10–15 menit.
13. Sebagai pemain, aku ingin game di-pause dengan Esc juga membekukan boss, supaya aku bisa berhenti kapan saja.

### Keputusan implementasi

- BossBrain adalah kelas C# biasa yang menerima waktu berjalan dan kejadian (siklus selesai, harpoon menancap, gauge berhasil, gauge gagal, oksigen habis, jala mengenai boss) dan mengeluarkan state. Komponen MonoBehaviour tipis meneruskan Time.deltaTime dan kejadian dari scene, lalu membagikan state ke rig, pola, kamera dan efek.
- Transisi fase: 2–3 detik, boss kebal, serangan dibersihkan, drain oksigen berhenti, gelembung oksigen muncul (Bagian 5), lalu kelemahan berikutnya menyala sebentar sebagai petunjuk.
- Fase 3 selesai: boss masuk state Pingsan, tidak menyerang dan tidak bergerak. Pemain melempar jala ke boss. Jala yang mengenai memulai gauge final dengan kesulitan tertinggi.
- Gauge final gagal: kembali ke Pingsan dan pemain bisa melempar jala lagi. Boss tidak bangun. Drain oksigen tetap berjalan, jadi kalah masih mungkin.
- Gauge final berhasil: boss masuk state Tertangkap, ikan langka masuk ke hasil tangkapan (storage) untuk dijual di Lapak Hari 3, lalu scene berlanjut ke alur Lapak dan cek uang.
- Kalah: layar oksigen habis yang sama dengan fase lain, lalu scene boss dimuat ulang dari awal dengan intro singkat. Tidak ada checkpoint per fase.
- Pause memakai pause global (Time.timeScale). BossBrain hanya bergerak lewat waktu yang diteruskan kepadanya, jadi ikut berhenti.
- Penangkapan berhasil atau kalah memicu save otomatis hanya kalau fitur save (Bonus) jadi dibuat.

### Pengujian

- Seam BossBrain: urutan state dari Intro sampai Tertangkap mengikuti mesin state di atas, dengan masukan kejadian yang disusun.
- Seam BossBrain: selama Transisi dan Pingsan tidak ada pola yang dipilih.
- Seam BossBrain: gauge final gagal kembali ke Pingsan, bukan ke fase 3.
- Seam BossBrain: oksigen habis dari state mana pun menghasilkan Kalah.
- Seam BossBrain: state Tertangkap mengeluarkan kejadian ikan langka tertangkap tepat sekali.
- Manual: pertarungan penuh oleh pemain yang lancar selesai dalam 2–3 menit (diukur dengan stopwatch di build mingguan).
- Manual: Esc di tengah laser membekukan laser dan boss.

## Bagian 7 — Feedback progres tanpa HUD

Boss fight tidak punya HUD boss. Progres terbaca dari tubuh boss sendiri: tiap gauge berhasil membuat kelemahan berkedip, warnanya menggelap dan memercikkan partikel. Kelemahan yang hancur diganti satu sprite rusak. Jadi Reva hanya perlu menggambar 3 sprite rusak tambahan.

| Kejadian | Feedback visual | Audio |
| --- | --- | --- |
| Boss lengah | Kelemahan aktif menyala dan berdenyut | Bunyi denting tanda lengah |
| Harpoon memantul | Percikan kecil di titik kena | "Clink" |
| Gauge berhasil (segmen 1 dan 2) | Kelemahan berkedip putih, tint makin gelap, partikel | Raungan pendek boss |
| Kelemahan hancur (segmen 3) | Sprite rusak menggantikan bagian itu, partikel besar, screen shake | Raungan panjang |
| Acep terkena | Acep berkedip, knockback, screen shake kecil | SFX kena |
| Boss pingsan | Semua cahaya boss padam, mata redup | Musik turun |
| Tertangkap | Efek tangkap Hari 1 versi besar | SFX tangkap + jingle |

### User Stories

1. Sebagai pemain, aku ingin melihat kelemahan makin rusak setiap gauge berhasil, supaya aku tahu progresku tanpa bar HP.
2. Sebagai pemain, aku ingin kelemahan yang hancur benar-benar terlihat rusak (lengan layu, sensor padam), supaya kemenangan kecil terasa nyata.
3. Sebagai pemain, aku ingin kelemahan yang sudah hancur tidak lagi menyala, supaya aku tidak salah membidik.
4. Sebagai pemain, aku ingin bunyi tanda lengah yang khas, supaya aku tahu saatnya menyerang walau sedang melihat ke arah lain.
5. Sebagai pemain, aku ingin raungan boss berbeda untuk segmen hancur dan kelemahan hancur, supaya aku bisa membedakannya dari suara saja.
6. Sebagai pemain, aku ingin musik boss berubah atau naik intensitas di fase 3, supaya klimaksnya terasa.
7. Sebagai pemain, aku ingin feedback terkena terasa jelas tapi tidak menutupi layar, supaya aku tetap bisa membaca serangan berikutnya.
8. Sebagai art lead, aku ingin efek retak dan menggelap dibuat di Unity, bukan digambar per segmen, supaya bebanku tidak bertambah 9 sprite.
9. Sebagai programmer, aku ingin semua feedback dipicu dari kejadian BossBrain, supaya efek tidak mengubah aturan permainan.

### Keputusan implementasi

- Komponen feedback berlangganan kejadian dari BossBrain (lengah mulai, segmen hancur, kelemahan hancur, fase berganti, pingsan, tertangkap) dan memutar efek. Ia tidak membaca input dan tidak mengubah state.
- Kerusakan per segmen: kedip putih singkat lewat material atau shader flash, tint per segmen makin gelap (misalnya 100%, 75%, 50%), dan burst partikel. Semua dibuat di Unity.
- Kerusakan saat kelemahan hancur: potongan sprite bagian itu ditukar ke versi rusak. Tiga sprite rusak: bonggol lengan atas (dipakai untuk kiri dan kanan, di-flip), titik sensor padam, dan rahang/tenggorokan rusak.
- Kelemahan aktif menyala lewat 2D Light kecil atau efek glow yang berdenyut, dan hanya aktif saat lengah.
- Screen shake memakai CameraShake yang sudah ada, dengan intensitas berbeda untuk terkena, segmen hancur dan kelemahan hancur.
- Audio: musik boss satu track dengan layer atau versi lebih intens di fase 3 (kalau waktu tidak cukup, cukup satu track). SFX diambil dari sumber bebas lisensi dan dicatat kreditnya sesuai aturan tim.
- Efek tambahan di luar tabel di atas termasuk Bonus dan dipotong pertama kalau 21 Desember mepet.

### Pengujian

- Seam BossBrain: setiap gauge berhasil mengeluarkan kejadian segmen hancur, dan segmen ketiga mengeluarkan kejadian kelemahan hancur, bukan segmen hancur.
- Manual: tester baru bisa menyebut fase ke berapa dan kira-kira berapa sisa segmen hanya dengan melihat boss, tanpa diberi tahu.
- Manual: kelemahan yang sudah hancur tidak pernah menyala lagi.
- Manual: setiap baris di tabel feedback terlihat dan terdengar di build.

## Lampiran

### Angka tuning awal

Semua angka ini adalah nilai awal untuk graybox dan disimpan di satu ScriptableObject konfigurasi boss. Penyesuaian final dilakukan di M7 bersama angka ekonomi.

| Parameter | Fase 1 | Fase 2 | Fase 3 | Catatan |
| --- | --- | --- | --- | --- |
| Serangan per siklus | 2 | 2–3 | 3 | Maks 2 pola bersamaan |
| Telegraph (dtk) | 0,8 | 0,8 | 0,8 | Serangan balasan 0,5 |
| Jumlah bola kipas | 5 | 6 | 7 | Minimal 1 celah |
| Sudut kipas (°) | 60 | 70 | 80 |  |
| Kecepatan bola (unit/dtk) | 4 | 5 | 6 |  |
| Sapuan laser (°) | — | 90 | 90 |  |
| Durasi sapuan laser (dtk) | — | 2,0 | 1,6 |  |
| Ledakan delay | — | — | 3×, 1,0 dtk | Jeda antar ledakan 0,4 dtk |
| Jendela lengah (dtk) | 4 | 3,5 | 3 | Dibekukan saat gauge |
| Segmen kelemahan | 3 | 3 | 3 |  |
| Lebar zona sukses gauge | 100% (dasar Hari 1) | 80% | 65% | Gauge final 50% |
| Kekuatan tarikan boss | 1,0× | 1,3× | 1,6× | Gauge final 1,8× |
| Damage per hit | 15% | 15% | 15% | Semua sumber |
| Kebal setelah kena (dtk) | 1,0 | 1,0 | 1,0 |  |
| Drain oksigen | 50% laju Stage 1 | 50% | 50% | Berhenti saat intro dan transisi |
| Gelembung oksigen | — | 1 × 25% | 2 × 25% | Muncul saat transisi menuju fase itu |
| Ketahanan karang | 4 hit |  |  | 2–3 karang, tidak pulih antar fase |
| Slow-mo bidik | 1,5 dtk, cooldown 3 dtk |  |  | Hanya di scene boss |
| Transisi fase (dtk) | 2,5 | 2,5 | — |  |

### Pembagian kerja aset

| Aset | Pemilik | Catatan |
| --- | --- | --- |
| Potongan sprite boss (badan, rahang, 8 lengan bersegmen, 2 bonggol, titik sensor) | Reva | Dari sketsa yang sudah ada, menghadap depan |
| 3 sprite rusak (bonggol, sensor padam, rahang/tenggorokan) | Reva | Satu-satunya tambahan dari keputusan tanpa HUD |
| Efek serangan: bola, garis telegraph, laser, lingkaran target, ledakan | May | Versi sementara cukup bentuk dan warna |
| Karang pelindung utuh, retak, hancur | May | Bisa memakai kit tile The Trench |
| Background Dark Abyss dan pencahayaan 2D | Radja | Recolor Sunpetall |
| Rig modular, efek kedip, tint, glow, partikel, screen shake | Radja | Di Unity |
| Layout arena dan posisi karang | Fais | Graybox dengan ukuran final |
| Musik boss dan SFX (lengah, clink, raungan, kena, tangkap) | May | Bebas lisensi, kredit dicatat |

### Urutan kerja untuk Claude Code + Unity MCP

Kerjakan satu bagian per sesi supaya konteksnya tetap kecil, dan uji sebelum lanjut.

1. BossBrain dan konfigurasi boss, dengan tes EditMode untuk aturan Bagian 3, 4 dan 6, tanpa scene.
2. Scene arena graybox, kamera dan intro (Bagian 1), boss berupa kotak.
3. Rig modular dengan sprite sementara dan gerak melayang (Bagian 2).
4. Tiga modul pola dan telegraph (Bagian 3).
5. Hubungkan harpoon, gauge dan slow-mo terbatas ke kelemahan (Bagian 4).
6. Oksigen, damage, gelembung dan karang (Bagian 5).
7. Transisi, pingsan, jala, gauge final, kalah dan ulang, serta sambungan ke Lapak (Bagian 6).
8. Feedback, sprite rusak dan audio (Bagian 7), lalu ganti sprite sementara dengan final.

### Di luar scope

- Checkpoint per fase. Oksigen habis selalu mengulang boss dari awal.
- HUD boss dalam bentuk apa pun (bar HP, ikon kelemahan).
- Sprite boss tampak samping atau sprite yang berputar.
- Kontrol baru, upgrade senjata, atau senjata selain harpoon dan jala.
- Lebih dari 2 pola berjalan bersamaan.
- Pemanggilan ikan kecil dan efek tambahan. Keduanya Bonus dan dipotong pertama.

### Catatan lain

- Kriteria penerimaan boss di dokumen perencanaan tetap berlaku: tiga fase dengan pola berbeda, serangan mengurangi oksigen, boss ditangkap saat lengah, oksigen habis mengulang boss.
- Fitur dibekukan 21 Desember. Kalau mepet, urutan potong mengikuti dokumen perencanaan, lalu pemanggilan ikan kecil dan efek tambahan.
- Nama boss untuk intro belum ditentukan.
