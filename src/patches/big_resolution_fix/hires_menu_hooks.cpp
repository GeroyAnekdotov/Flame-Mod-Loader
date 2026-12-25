//
// Places where the game's own functions hand over to the native high-resolution menu (hires_menu.h)
//
// Every function here is replaced as a whole (replace_globals.txt), but does something of its own only while a menu above
// 640x480 is shown. In every other case - a menu of 640x480, a match - the game's original code runs, which stays in
// the executable at its address.
//

#include "hires_menu.h"

#include <dk2/CCamera.h>
#include <dk2/CPCEngineInterface.h>
#include <dk2/CursorDrawer.h>
#include <dk2/MyBitMask.h>
#include <dk2/MyDdSurfaceEx.h>
#include <dk2/MyNBitTexture.h>
#include <dk2/MySurface.h>
#include <dk2/button/CTextInput.h>
#include <dk2/button/button_types.h>
#include <dk2/components/CFrontEndComponent.h>
#include <dk2/gui/CGuiManager.h>
#include <dk2/text/render/FontObj.h>
#include <dk2/text/render/MyFontEntryHeader.h>
#include <dk2/text/render/MyFontRendererBase.h>
#include <dk2/text/render/MyStringTexture.h>
#include <dk2/text/render/MyTextRenderer.h>
#include <dk2/text/textmap/font/MyTextFont.h>
#include <dk2_functions.h>
#include <dk2_globals.h>
#include <algorithm>

using namespace dk2;
namespace hires = patch::hires_menu;

namespace {

    // the game's own code of a replaced function
    template<typename Ret, typename... Args>
    Ret original(uint32_t va, Args... args) {
        return ((Ret (__cdecl *)(Args...)) va)(args...);
    }
    template<typename Ret, typename... Args>
    Ret originalStd(uint32_t va, Args... args) {
        return ((Ret (__stdcall *)(Args...)) va)(args...);
    }
    template<typename Ret, typename... Args>
    Ret originalThis(uint32_t va, void *self, Args... args) {
        return ((Ret (__thiscall *)(void *, Args...)) va)(self, args...);
    }

    void updateGuiSize(CGuiManager *gui) {
        Size2i size = hires::guiSize();
        gui->width = size.w;
        gui->height = size.h;
    }

    // gui pixels -> units of the window and button configs
    Pos2i toVirtual(CGuiManager *gui, const Pos2i &pos) {
        return {pos.x * 2560 / (int) gui->width, pos.y * 1920 / (int) gui->height};
    }

    bool containsPos(const AABB &area, const Pos2i &pos) {
        return area.minX <= pos.x && pos.x < area.maxX && area.minY <= pos.y && pos.y < area.maxY;
    }

    CButton *handleClick(CButton *btn, CDefaultPlayerInterface *plif) {
        return (CButton *) btn->v_f8_handleClick(plif);
    }

    bool hasClickSound(CButton *btn) {
        return btn->f6F_kind != BT_CVerticalSlider && btn->f6F_kind != BT_CHorizontalSlider && btn->f38_unkIdx != 0;
    }

    // 005452A0: a click on another player in the multiplayer lobby changes the alliance with him
    void toggleAllianceAt(CFrontEndComponent *front, const Pos2i &pos) {
        memset(front->listItemToPlayerIdx, 0xFF, sizeof(front->listItemToPlayerIdx));
        int count = 0;
        for (int i = 0; i < front->playersCount && i < 8; ++i) {
            if (g_MyPlayerConfig_instance_arr[i].flags & 7) front->listItemToPlayerIdx[count++] = i;
        }
        int slot = WeaNetR_instance.playersSlot;
        for (int i = 0; i < count && i < g__humanPlayersCount + g__aiPlayersCount; ++i) {
            if (!containsPos(front->aabb15_x8[i], pos)) continue;
            int playerIdx = front->listItemToPlayerIdx[i];
            if (playerIdx == slot) continue;
            char &relation = g_MyPlayerConfig_instance_arr[slot]._relations1[playerIdx];
            relation = relation == 0;
        }
    }

    // Color of a surface's transparent pixels in its own format, as 005B57F0 calculates it before a copy
    DWORD colorKeyOf(MyDdSurfaceEx *surf, const MySurfDesc &desc) {
        if (desc.dwRGBBitCount == 8) return (uint8_t) surf->dd_surf.dwColorSpaceValue_00;
        const DWORD color = *(DWORD *) &surf->dd_surf.fld10_00;
        auto channel = [color](uint32_t bits, uint32_t highest) -> DWORD {
            MyBitMask mask;
            mask.constructor((int) bits, highest);
            return mask.mask & (color >> (mask.rshift & 0x1F) << (mask.lshift & 0x1F));
        };
        return channel(desc.dwRGBAlphaBitMask, 31) | channel(desc.dwBBitMask, 7)
            | channel(desc.dwGBitMask, 15) | channel(desc.dwRBitMask, 23);
    }

    CCamera *g_menuCamera = nullptr;  // while the camera of the menu is applied
}


// ---------------------------------------------------------------- mouse

int dk2::CGuiManager::sub_52BC50(CDefaultPlayerInterface *plif) {
    if (!hires::isActive()) return originalThis<int>(0x0052BC50, this, plif);
    updateGuiSize(this);
    this->isButtonVisited = 0;
    this->fA4 = 0;
    this->fA8 = 0;
    this->mousePos = hires::screenToGui(*MyWindow_instance.getMousePos());
    int isCursorAtButton = this->probably_isCursorAtButton();
    Pos2i cursor = toVirtual(this, this->mousePos);

    if (this->f18 == 1) this->pbtn_A0 = this->pBtn;
    if (!this->is_clicked) {
        if (this->pbtn_A0) this->pbtn_A0 = handleClick(this->pbtn_A0, plif);
    } else if (CButton *captured = this->pbtn_A0) {
        this->pbtn_A0 = handleClick(captured, plif);
        if (!this->pbtn_A0 && hasClickSound(captured)) {
            NameCfg &sound = nameList[captured->f38_unkIdx];
            if (sound.f2C) g_MySound_ptr->v_fun_567810(0, sound.f24, sound.f2C);
        }
    } else {
        for (CWindow *win = this->windowListEnd.f5E_next; win; win = win->f5E_next) {
            if (!win->f44_isCurrent) continue;
            this->currentWin = win;
            AABB area;
            if (!containsPos(*win->sub_52CDC0(&area), this->pos) || this->isButtonVisited) continue;
            this->isButtonVisited = 1;
            if (!win->f66_buttons) continue;
            for (CButton *btn = win->f66_buttons; btn; btn = btn->f78_next) {
                if (!btn->f5D_isVisible) continue;
                btn->visitCursor(&this->pos);
                if (!btn->containsPoint(&this->pos) || btn->f5D_isVisible != 1 || this->pbtn_A0) continue;
                if (hasClickSound(btn)) {
                    NameCfg &sound = nameList[btn->f38_unkIdx];
                    if (sound.f28) g_MySound_ptr->v_fun_567810(0, sound.f24, sound.f28);
                }
                this->pbtn_A0 = handleClick(btn, plif);
            }
            this->is_clicked = 0;
        }
    }

    for (CWindow *win = this->windowListEnd.f5E_next; win; win = win->f5E_next) {
        if (!win->f44_isCurrent) continue;
        this->currentWin = win;
        AABB area;
        if (!containsPos(*win->sub_52CDC0(&area), cursor)) {
            win->f4E_isHovered = 0;
            for (CButton *btn = win->f66_buttons; btn; btn = btn->f78_next) {
                if (btn->f20_tickFun) btn->f20_tickFun(btn, plif);
                if (btn == this->pbtn_A0) continue;
                btn->f45_containsCursor = 0;
                btn->f3D__isPressed = 0;
                btn->field_41 = 0;
            }
            continue;
        }
        this->isButtonVisited = 1;
        win->f4E_isHovered = 1;
        if (!win->f66_buttons) continue;
        for (CButton *btn = win->f66_buttons; btn; btn = btn->f78_next) {
            if (btn->f20_tickFun) btn->f20_tickFun(btn, plif);
            if (!btn->f5D_isVisible) continue;
            btn->visitCursor(&cursor);
            if (!btn->f45_containsCursor) continue;
            this->fA4 = (uint32_t) btn;
            if (btn->field_6B) this->fA8 = (int) btn;
        }
        this->is_clicked = 0;
    }
    return isCursorAtButton;
}

int dk2::CGuiManager::probably_isCursorAtButton() {
    if (!hires::isActive()) return originalThis<int>(0x0052BFC0, this);
    updateGuiSize(this);
    this->isButtonVisited = 0;
    Pos2i cursor = toVirtual(this, this->mousePos);
    for (CWindow *win = this->windowListEnd.f5E_next; win; win = win->f5E_next) {
        if (!win->f44_isCurrent) continue;
        AABB area;
        if (!containsPos(*win->sub_52CDC0(&area), cursor)) continue;
        if (!win->field_62_bool) return 1;
        if (!win->f66_buttons) continue;
        for (CButton *btn = win->f66_buttons; btn; btn = btn->f78_next) {
            if (!btn->f5D_isVisible) continue;
            btn->visitCursor(&cursor);
            if (btn->f45_containsCursor) return 1;
        }
        return 0;
    }
    return 0;
}

int dk2::CGuiManager::fun_52C0A0(Pos2i mousePos, int keyCode, int isPressed) {
    if (!hires::isActive()) return originalThis<int>(0x0052C0A0, this, mousePos, keyCode, isPressed);
    updateGuiSize(this);
    this->isButtonVisited = 0;
    Pos2i cursor = toVirtual(this, hires::screenToGui(mousePos));

    auto click = [&]() {
        this->pos = cursor;
        this->is_clicked = 1;
        if (keyCode == 0xF0) this->fC0 = isPressed;
        else if (keyCode == 0xF1) this->fC4 = isPressed;
        else if (keyCode == 0xF2) this->fC8 = isPressed;
        return 1;
    };

    if (this->pbtn_A0) {
        this->pbtn_A0->visitCursor(&cursor);
        return click();
    }
    if (this->inputFieldTypingText) return 1;
    if (this->spinButtonActive) return 1;
    for (CWindow *win = this->windowListEnd.f5E_next; win; win = win->f5E_next) {
        if (!win->f44_isCurrent) continue;
        AABB area;
        if (!containsPos(*win->sub_52CDC0(&area), cursor)) continue;
        if (!win->field_62_bool || !win->f66_buttons) return click();
        for (CButton *btn = win->f66_buttons; btn; btn = btn->f78_next) {
            if (!btn->f5D_isVisible) continue;
            btn->visitCursor(&cursor);
            if (btn->f45_containsCursor) return click();
        }
        return 0;
    }
    return 0;
}

int __cdecl dk2::CFrontEndComponent_onMouseAction(
        int keyCode, int isPressed, int mouseX, int mouseY, CFrontEndComponent *front) {
    if (!hires::isActive()) return original<int>(0x0052FBF0, keyCode, isPressed, mouseX, mouseY, front);
    static AABB activeInputArea {0, 0, 0, 0};
    front->timestampMs = getTimeMs();
    CGuiManager &gui = front->cgui_manager;
    if (isPressed) {
        Pos2i pos = hires::screenToGui({mouseX, mouseY});
        // a click outside of the active input field finishes the input
        if (g_mouseAct_bool73EDA0 && !containsPos(activeInputArea, pos)) {
            gui.inputFieldTypingText = 0;
            gui.spinButtonActive = 0;
            gui.pbtn_A0 = NULL;
            if (CTextInput *input = (CTextInput *) g_button73ED9C) {
                input->f3D__isPressed = 0;
                if (input->field_284 == 1 && wcslen(gui.str) == 0) {
                    input->v_fun_52CA70(input->str1);
                } else {
                    input->v_fun_52CA70(gui.str);
                }
                if (input->f70_id != 460 && input->f49_leftClickHandler) {
                    input->f49_leftClickHandler(
                        input->f63_clickHandler_arg1, input->f67_clickHandler_arg2, (CDefaultPlayerInterface *) front);
                }
                input->field_280 = 0;
            }
            g_mouseAct_bool73EDA0 = 0;
            g_button73ED9C = NULL;
        }
        CWindow *window = &gui.windowListEnd;
        while (window && !window->f44_isCurrent) window = window->f5E_next;
        for (CButton *btn = window ? window->f66_buttons : NULL; btn; btn = btn->f78_next) {
            if (btn->f6F_kind != BT_CTextInput) continue;
            AABB screenArea, area;
            btn->fun_528520((int *) &screenArea);
            gui.scaleAabb_2560_1920(&area, &screenArea);
            if (!containsPos(area, pos)) continue;
            activeInputArea = area;
            g_mouseAct_bool73EDA0 = 1;
            g_button73ED9C = btn;
            break;
        }
        sub_5392E0(keyCode, front);
        if (front->_tableTy == 16) toggleAllianceAt(front, pos);
    }
    gui.fun_52C0A0({mouseX, mouseY}, keyCode, isPressed);
    return 1;
}


// ---------------------------------------------------------------- mouse cursor

int *dk2::CursorDrawer::setCursorImage(
        int *pstatus, MyDdSurfaceEx *newCursor, AABB *newCursorAabb, Pos2i *cursorToMouseOffs) {
    if (!hires::isActive() || !newCursor)
        return originalThis<int *>(0x005DC120, this, pstatus, newCursor, newCursorAabb, cursorToMouseOffs);
    int status;
    Pos2i size {
        hires::cursorLength(newCursorAabb->maxX - newCursorAabb->minX),
        hires::cursorLength(newCursorAabb->maxY - newCursorAabb->minY),
    };
    if (size.x > this->cursorSurfSize.x || size.y > this->cursorSurfSize.y) {
        if (this->isCursorsCreated) {
            if (this->prevIdx) {  // removes the old cursor from the screen
                Pos2i cursorPos {this->cursorAabbScreenCut[0].minX, this->cursorAabbScreenCut[0].minY};
                this->updateCursorAndDraw(&cursorPos, NULL);
            }
            this->releaseCursorSurfaces();
        }
        this->cursorSurfSize.x = std::max(this->cursorSurfSize.x, size.x);
        this->cursorSurfSize.y = std::max(this->cursorSurfSize.y, size.y);
    }
    if (!this->isCursorsCreated && *this->recreateCursorSurfaces(&status) < 0) return *pstatus = status, pstatus;
    for (AABB &area : this->ingameCursorFullSize) {
        area.move(0, 0);
        area.maxX = area.minX + this->cursorSize.x;
        area.maxY = area.minY + this->cursorSize.y;
    }
    this->cursorSize = size;
    AABB area {
        this->ingameCursorFullSize[0].minX, this->ingameCursorFullSize[0].minY,
        this->ingameCursorFullSize[0].minX + size.x, this->ingameCursorFullSize[0].minY + size.y,
    };
    if (!hires::drawCursorImage(&this->cursorSurf[0].ddSurfEx, area, newCursor, *newCursorAabb)) {
        static_MyDdSurfaceEx_BltWait(
            &status, &this->cursorSurf[0].ddSurfEx, area.minX, area.minY, newCursor, newCursorAabb, 0);
        if (status < 0) return *pstatus = status, pstatus;
    }
    this->mouseToCursorOffs.x = -(cursorToMouseOffs->x ? hires::cursorLength(cursorToMouseOffs->x) : 0);
    this->mouseToCursorOffs.y = -(cursorToMouseOffs->y ? hires::cursorLength(cursorToMouseOffs->y) : 0);
    this->doCursorRedraw = 1;
    return *pstatus = 0, pstatus;
}


// ---------------------------------------------------------------- pictures

int dk2::CFrontEndComponent::draw2dGui_0() {
    hires::GuiDrawScope guiDrawScope;
    return originalThis<int>(0x005334C0, this);
}

int *__cdecl dk2::static_MyDdSurfaceEx_BltWait(
        int *pstatus, MyDdSurfaceEx *dst, uint32_t x, uint32_t y, MyDdSurfaceEx *src, AABB *area, int flags) {
    if (hires::GuiDrawScope::isCurrentThread() && dst == MyWindow_instance.getCurOffScreenSurf()) {
        const bool transparent = (flags & DDBLTFAST_SRCCOLORKEY) != 0;
        if (transparent) {
            const DWORD color = colorKeyOf(src, src->updateDesc()->desc);
            DDCOLORKEY key {color, color};
            src->dd_surf.dd_surface->SetColorKey(DDCKEY_SRCBLT, &key);
        }
        if (hires::drawSurface(dst, (int) x, (int) y, src, area, transparent)) return *pstatus = 0, pstatus;
    }
    return original<int *>(0x005B57F0, pstatus, dst, x, y, src, area, flags);
}

int *dk2::MySurface_static_copy(int *pstatus, MySurface *dst, int x, int y, MySurface *src, AABB *area, int mode) {
    if (hires::isActive()
        && src->size.w && src->size.h && src->lpSurface && dst->lpSurface && src->desc.eq(&g_confSurfDesc)
        && (!area || area->minX >= 0 && area->minX <= area->maxX && area->maxX <= src->size.w
            && area->minY >= 0 && area->minY <= area->maxY && area->maxY <= src->size.h)
        && hires::drawSprite(dst, x, y, src, area, mode == 1)) return *pstatus = 0, pstatus;
    return originalStd<int *>(0x0052CF90, pstatus, dst, x, y, src, area, mode);
}


// ---------------------------------------------------------------- texts

int **dk2::MyFontRendererBase::renderChar(int **pstatus, Pos2i *chrPos, int fontChrIdx, AABB *out, FontObj *fontObj) {
    if (hires::isActive()) {
        MySurface *surf = g_myRenderSurface;
        const int idx = fontChrIdx & 0xFFFF;  // the game's code leaves something else in the upper half
        if (MyTextFont *font = fontObj->getFont_addRef()) {
            bool drawn = false;
            MyFontEntryHeader *desc = font->getCharDesc((uint16_t) idx);
            if (!surf->desc.isBytePerPixel && font->getCharBuffer((uint16_t) idx) && desc->chr != ' ') {
                AABB charArea {0, 0, (uint16_t) desc->width, (uint16_t) desc->height};
                Pos2i pos {chrPos->x + desc->offsX, chrPos->y + desc->offsY};
                AABB area;
                AABB_probably_alignToSurface(&area, &charArea, &pos, surf);
                if (area.minX != area.maxX && area.minY != area.maxY
                    && hires::drawGlyph(surf, fontObj, font, idx, *chrPos)) {
                    const AABB *clip = getCharRenderSurfAabb();
                    pos.x = std::max(pos.x, clip->minX);
                    pos.y = std::max(pos.y, clip->minY);
                    *out = {pos.x, pos.y, pos.x + area.maxX - area.minX, pos.y + area.maxY - area.minY};
                    drawn = true;
                }
            }
            font->v_release();
            if (drawn) return *(int *) pstatus = 0, pstatus;
        }
    }
    return originalThis<int **>(0x006337A0, this, pstatus, chrPos, fontChrIdx, out, fontObj);
}

// Draws a text with its glow into a surface. The original does the same without remembering the text
char dk2::CFrontEndComponent::sub_536370(MyStringTexture *mst) {
    auto &renderer = *(MyTextRenderer *) &g_lazy_off_70D608;
    if (!hires::isActive()) return originalThis<char>(0x00536370, this, mst);
    // created at the first use, here or in the original
    if (!(g_lazyInitFlags & 1)) renderer.constructor();
    if (!(g_lazyInitFlags & 2)) g_mySurface_0.constructor_empty();
    if (!(g_lazyInitFlags & 4)) a4.constructor_empty();
    g_lazyInitFlags |= 7;
    FontObj *const fonts[] {
        g_curFontObj, &g_FontObj2_instance, &g_FontObj3_instance, &g_FontObj4_instance, &g_FontObj5_instance,
        &g_FontObj6_instance, &g_FontObj7_instance, &g_FontObj8_instance, &g_FontObj9_instance,
    };
    if (mst->fontObjType < 1 || mst->fontObjType > 9) return 0;
    g_curFontObj = fonts[mst->fontObjType - 1];

    int status;
    g_curFontObj->reset_f10(&status);
    g_mySurface_p2 = g_myRenderSurface;
    setDrawSurface(mst->surf_360C);
    if (mst->fld21_2 >= 0 && mst->fld21_2 <= 3) {
        renderer.selectMyCR(&status, mst->fld21_2);
        renderer.selectMyTR(&status, mst->fld21_2 == 3 ? 3 : 2);
    }
    g_curFontObj->setColor(&status, (Bgraf *) mst->psmth);
    renderer.renderText(&status, mst->aabb, (uint8_t *) mst->string_MB, g_curFontObj, (uint32_t *) mst->cur_aabb);

    mst->cur_aabb->minX -= 6;
    mst->cur_aabb->maxX += 6;
    mst->cur_aabb->minY -= 6;
    mst->cur_aabb->maxY += 6;
    if (*mst->surf_360C->copyAreaTo(&status, &g_mySurface_0, mst->cur_aabb) < 0) return 0;
    if (*mst->surf_39A4->copyAreaTo(&status, &a4, mst->cur_aabb) < 0) return 0;

    const int radius = mst->fld1C_3 ? (uint8_t) mst->fld1C_3 : 3;
    Bgraf *glowColor = mst->fld18_0 ? (Bgraf *) mst->fld18_0 : (Bgraf *) &this->f30332;
    this->cglow.sub_5524F0(&status, &a4, &g_mySurface_0, radius, glowColor);
    this->cglow.sub_552620(&status, &g_mySurface_0, &a4, 1.0);

    g_curFontObj->checkFlag8(&status);
    {
        hires::RecordText record(mst->surf_360C);
        renderer.renderText(&status, mst->aabb, (uint8_t *) mst->string_MB, g_curFontObj, NULL);
    }
    g_curFontObj->setColor(&status, &this->color5FF4);
    setDrawSurface(g_mySurface_p2);
    return 1;
}


// ---------------------------------------------------------------- lines, frames and fills

char __cdecl dk2::static_MyNBitTexture_f0(int x, int y, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) return (char) scale.fill({x, y, x + 1, y + 1}, color);
    return original<char>(0x005B30C0, x, y, color);
}

int __cdecl dk2::static_MyNBitTexture_f4(AABB *area, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) return (g_surf_f0 & 4) != 0 ? scale.frame(*area, color) : scale.fill(*area, color);
    return original<int>(0x005B30F0, area, color);
}

int __cdecl dk2::static_MyNBitTexture_f8(AABB *area, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) return scale.frame(*area, color);
    return original<int>(0x005B3130, area, color);
}

int __cdecl dk2::static_MyNBitTexture_f1C(int x1, int y1, int x2, int y2, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) {
        Pos2i from = scale.map(x1, y1), to = scale.map(x2, y2);
        x1 = from.x, y1 = from.y, x2 = to.x, y2 = to.y;
    }
    return original<int>(0x005B3170, x1, y1, x2, y2, color);
}

int16_t __cdecl dk2::static_MyNBitTexture_f20(int x, int y, int length, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) return (int16_t) scale.fill({std::min(x, x + length), y, std::max(x, x + length), y + 1}, color);
    return original<int16_t>(0x005B31E0, x, y, length, color);
}

int __cdecl dk2::static_MyNBitTexture_f24(int x, int y, int length, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) return scale.fill({x, std::min(y, y + length), x + 1, std::max(y, y + length)}, color);
    return original<int>(0x005B3250, x, y, length, color);
}

int __cdecl dk2::static_MyNBitTexture_f10(int x, int y, int radius, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) {
        Pos2i center = scale.map(x, y);
        x = center.x, y = center.y, radius = scale.mapLength(radius);
    }
    return original<int>(0x005B32C0, x, y, radius, color);
}

uint8_t *__cdecl dk2::MyNBitTexture_f14_renderIfInScreen(int x, int y, int radius, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) {
        Pos2i center = scale.map(x, y);
        x = center.x, y = center.y, radius = scale.mapLength(radius);
    }
    return original<uint8_t *>(0x005B3340, x, y, radius, color);
}

char __cdecl dk2::static_MyNBitTexture_f18(int x, int y, int radius, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) {
        Pos2i center = scale.map(x, y);
        x = center.x, y = center.y, radius = scale.mapLength(radius);
    }
    return original<char>(0x005B33C0, x, y, radius, color);
}

int __cdecl dk2::MyNBitTexture_fC(AABB *area, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) return scale.fill(*area, color);
    return original<int>(0x005B3490, area, color);
}

char __cdecl dk2::static_MyNBitTexture_f30(int x, int y, const char *text, Bgraf color) {
    hires::PrimitiveScale scale;
    if (scale) {
        Pos2i pos = scale.map(x, y);
        x = pos.x, y = pos.y;
    }
    return original<char>(0x005B34D0, x, y, text, color);
}


// ---------------------------------------------------------------- loading screen

void __cdecl dk2::sub_510790(int progress, int isVisible) {
    if (!hires::isActive()) return original<void>(0x00510790, progress, isVisible);
    if (!isVisible) return;
    CWorld_instance.showLoadingScreen();
    CWorld_instance.releaseSurface();
    if (!MyWindow_instance.selectSurfToRender()) return;
    AABB bar {23, 445, 23 + progress * (188 - 23) / 33, 457};
    static_MyNBitTexture_f4(&bar, Bgraf {0x00, 0x6E, 0xFF, 0xFF, 0});
    MyWindow_instance.getSurf_unlock();
    MyWindow_instance.prepareScreen();
}


// ---------------------------------------------------------------- 3d background

// The game derives the view from the width of the screen. The gui is not as wide as a wide screen, so the background
// is given the width that belongs to the height of the gui (cameraWidth) and shows more at the sides
int dk2::CPCEngineInterface::maybe_cameraFun(int *args) {
    if (hires::isActive()) g_menuCamera = this->pCBridge->v_fD0_getCamera();
    int result = originalThis<int>(0x00598880, this, args);
    g_menuCamera = nullptr;
    return result;
}

void __cdecl dk2::MyCameraState_575A00(MyCameraState *state, float interpolation) {
    CCamera *cam = g_menuCamera;
    g_menuCamera = nullptr;
    if (!cam || cam->_mode == 7) return original<void>(0x00575A00, state, interpolation);
    MyCameraState adjusted = *state;
    const float ratio = hires::cameraWidth() / (float) MyWindow_instance.dwWidth;
    if (cam->_mode == 0x12) {  // a camera flight: the field of view belongs to the width
        adjusted.ww240 *= ratio;
    } else {  // the distance from the point the camera looks at is inversely proportional to the width
        const Vec3i &pos = cam->arrx3__worldCameraPos, &offs = cam->arrx3_D74;
        const float x = (float) (pos.x + offs.x) / 4096.f;
        const float y = (float) (pos.y + offs.y) / 4096.f;
        const float z = (float) (pos.z + offs.z) / -4096.f;
        adjusted.v3f.x = x + (state->v3f.x - x) / ratio;
        adjusted.v3f.y = y + (state->v3f.y - y) / ratio;
        adjusted.v3f.z = z + (state->v3f.z - z) / ratio;
    }
    original<void>(0x00575A00, &adjusted, interpolation);
}
